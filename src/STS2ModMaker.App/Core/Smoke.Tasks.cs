using System.Text.Json;
using Microsoft.Web.WebView2.WinForms;
using static Maker.Core.Workspace;
namespace Maker.Core;

static partial class Smoke
{
    // Only OfflineCodex reaches this fixture. Real jobs must go through the CLI.
    internal static async Task<CodexReply> TaskAnswer(string prompt,Action<string> phase,CancellationToken token)
    {
        phase("离线测试 · 正在读取画面");
        if(prompt.Contains("iVBORw0KGgo")||prompt.Contains("using MegaCrit.Sts2.Core.Models.Events;"))
            throw new InvalidOperationException("不应包含原图或反编译实现");
        using var payload=JsonDocument.Parse(prompt.Split("输入数据：\n")[1].Split("\n本机原版参考")[0]);
        var text=payload.RootElement.GetProperty("request").GetString();
        await Task.Delay(text=="保持运行"?30000:450,token);
        StudioAnswer answer=text switch {
            "改费用" when payload.RootElement.GetProperty("focus").GetProperty("id").GetString()=="Beacon" =>
                new("费用改为 2。",[new("card","Beacon","cost","2")]),
            "共用规则"=>new("新增规则。",[new("framework","CombatRules","code","namespace Mod_WorkDesk; public static class CombatRules { public const int Bonus = 4; }")]),
            "追问" when payload.RootElement.GetProperty("history").GetArrayLength()>0 =>new("上轮的共用规则。",[]),
            "测试事件" when prompt.Contains("WhisperingHollow") && prompt.Contains("branches")=>new("已读取分支结构。",[]),
            _=>throw new InvalidDataException("测试未收到画面上下文："+text)
        };
        return new(Encode(answer),null);
    }

    static async Task QueueCheck(Func<string,object,Task<string>> call)
    {
        var project=Defaults.Sample();
        project.Id="QueueDemo";
        await call("save",new{project});
        var tasks=new List<(string Thread,string Turn)>();
        async Task<JsonElement> Call(string route,object body)=>Decode<JsonElement>(await call("codex/tasks/"+route,body));
        for(int n=0;n<5;n++)
        {
            var reply=await Call("send",new{project.Id,thread="",project,mode="direct",page="overview",text="保持运行",
                focus=(ItemRef?)null,selected=Array.Empty<ItemRef>(),allowDelete=false});
            tasks.Add((reply.GetProperty("thread").GetString()!,reply.GetProperty("turn").GetString()!));
        }
        async Task Check(int running,int queued)
        {
            for(int n=0;n<60;n++)
            {
                var state=await Call("state",new{project.Id,thread=""});
                if(state.GetProperty("running").GetInt32()==running && state.GetProperty("queued").GetInt32()==queued)
                {
                    Test(true,$"多任务 离线并发 {running}、等待 {queued}");return;
                }
                await Task.Delay(50);
            }
            throw new InvalidDataException("多任务队列未按时流转");
        }
        await Check(4,1);
        async Task<StudioTurn> Draft(string text)
        {
            var reply=await Call("send",new{project.Id,thread="",project=Decode<Project>(await call("load",new{project.Id})),mode="instant",page="card",text,
                focus=new ItemRef("card","Beacon"),selected=Array.Empty<ItemRef>(),allowDelete=false});
            var thread=reply.GetProperty("thread").GetString();
            for(int n=0;n<60;n++)
            {
                var data=await Call("state",new{project.Id,thread});
                var turn=data.GetProperty("turns")[0].Deserialize<StudioTurn>(Json)!;
                if(turn.State!="running")return turn;
                await Task.Delay(50);
            }
            throw new InvalidDataException("极速草稿被模型队列阻塞");
        }
        Test(await Draft("把这张牌改为2费") is {State:"applied",Local:true,Tokens:0,Built:false},"多任务 满载时本地改费仍可用");
        Test(await Draft("请分析新机制") is {State:"failed",Local:true,Tokens:0,Edits.Length:0},"多任务 极速草稿未识别不会转给模型");
        foreach(var task in tasks)
            await Call("stop",new{project.Id,task.Thread,task.Turn});
        await Check(0,0);
    }

    static async Task TaskUi(WebView2 view,Func<string,string,Task> wait,Func<string,string,Task> check,Func<string,Task> capture)
    {
        Task<string> Js(string js)=>view.ExecuteScriptAsync(js);
        await Js("""
            (()=>{
             const copy=structuredClone(template);copy.id='WorkDesk';copy.name='创作台验收';
             api('save',{project:copy}).then(list=>{ids=list;project(copy);go('card');document.querySelector('#taskOpen').click()})
            })()
            """);
        await wait("p.id==='WorkDesk' && !document.querySelector('#taskSend').disabled && document.querySelector('#taskPrompt').clientWidth>400","多任务 独立工程与本机连接");
        await Js("""
            window.sendTask=(text,mode)=>{
              document.querySelector('#taskMode').value=mode;
              document.querySelector('#taskPrompt').value=text;
              document.querySelector('#taskPrompt').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}))
            };
            sendTask('保持运行','chat')
            """);
        await wait("document.querySelector('#taskSend').textContent.includes('并行')&&!document.querySelector('#taskSend').disabled","多任务 运行中可继续输入和发送");
        await check("""
            if(document.querySelector('#taskPrompt').disabled || document.querySelector('#edit').inert || document.querySelector('#projects').disabled)return false;
            sendTask('改费用','direct');return true
            ""","多任务 编辑器、切换工程与助手未锁定");
        await wait("document.querySelectorAll('#taskList [data-state=running]').length===2","多任务 两个独立任务同时运行");
        await check("return document.querySelectorAll('#taskLanes button').length===4 && document.querySelectorAll('#taskLanes [data-phase=running]').length===2","多任务 独立分栏同时执行");
        await wait("current().cost===2&&!taskDesk.committing&&!!document.querySelector('#taskFlow .applied')","多任务 直接修改，自动回填当前卡牌");
        await Js("document.querySelector('#taskList [data-state=running]').click()");
        await wait("!document.querySelector('#taskStop').hidden","多任务 切回独立任务");
        await Js("document.querySelector('#taskStop').click()");
        await wait("!!document.querySelector('#taskList [data-state=stopped]')&&current().cost===2","多任务 单独停止不影响已应用的改动");
        await Js("document.querySelector('#taskNew').click()");
        await wait("!document.querySelector('#taskSend').disabled&&!!document.querySelector('#taskFlow .ideas')","多任务 新任务");
        await Js("sendTask('共用规则','review')");
        await wait("!!document.querySelector('#taskFlow [data-task^=\"apply:\"]')&&!p.framework.CombatRules","多任务 框架先预览，未覆盖工程");
        await Js("document.querySelector('#taskFlow [data-task^=\"apply:\"]').click()");
        await wait("p.framework.CombatRules?.includes('Bonus')===true&&!!document.querySelector('#taskFlow .applied')&&!taskDesk.committing","多任务 框架合并与真实编译");
        Test(File.Exists(Cache("checks","generated","WorkDesk","Framework.CombatRules.cs")) &&
            File.Exists(Cache("checks","dist","WorkDesk","WorkDesk.dll")),"多任务 框架 .cs 已参与构建，DLL 已生成");
        await Js("sendTask('追问','chat')");
        await wait("document.querySelector('#taskFlow').innerText.includes('上轮的共用规则')","多任务 同会话追问，聊天不写入");
        await check("""
            document.querySelector('#taskFlow [data-task^="jump:"]').click();
            return activeFramework()==='CombatRules'&&document.querySelector('#frameworkCode').value.includes('Bonus')
            ""","多任务 定位框架编辑器");
        await Task.Delay(380);
        await capture("layout-codex-tasks");
        await Js("document.querySelector('#taskFlow [data-task^=\"undo:\"]').click()");
        await wait("!p.framework.CombatRules&&p.items[0].cost===2&&!taskDesk.committing","多任务 独立撤销框架，保留卡牌改动");
        await Js("go('library');document.querySelector('[data-act=\"lib:event\"]').click()");
        await check("""
            const q=s=>document.querySelector(s);
            const m=db.models.find(m=>m.name==='WhisperingHollow'&&m.kind==='event');
            if(m.eventInfo.pages!==3 || m.eventInfo.choices!==2 || !m.eventInfo.acts.includes('Overgrowth'))return m.eventInfo;
            q('#libAct').value='Overgrowth';q('#libAct').dispatchEvent(new Event('change',{bubbles:true}));
            q('#libTag').value='金币';q('#libTag').dispatchEvent(new Event('change',{bubbles:true}));
            q('#query').value=m.name;q('#query').dispatchEvent(new Event('input',{bubbles:true}));
            return true
            ""","多任务 原版事件按章节、金币机制和名称筛选");
        await wait("libRows.length===1&&libRows[0].name==='WhisperingHollow'","多任务 定位事件原型");
        await Js("document.querySelector('#results button').click();document.querySelector('[data-act=\"refView:structure\"]').click()");
        await wait("document.querySelectorAll('#original .refPage').length===3","多任务 原版事件结构三页可视化");
        await Js("document.querySelector('#taskFold').click()");
        await Task.Delay(430);
        await capture("layout-event-library");
        await Js("document.querySelector('[data-act=\"refView:source\"]').click()");
        await wait("document.querySelector('#original').textContent.includes('class WhisperingHollow')","多任务 本地反编译原型可查");
        await check("""
            const field=document.querySelector('#sourceNeedle');
            field.value='EventOption';field.dispatchEvent(new Event('input',{bubbles:true}));
            return document.querySelector('#original .refMatch').textContent.includes('EventOption');
            ""","多任务 在反编译源码里定位事件选项");
        await Js("document.querySelector('[data-act=askReference]').click()");
        await wait("!document.querySelector('#taskReference').hidden &&!document.querySelector('#taskSend').disabled","多任务 联动参考上下文");
        await Js("sendTask('测试事件','chat')");
        await wait("document.querySelector('#taskFlow').innerText.includes('已读取分支结构')","多任务 事件分支传入对话，未传原始源码或图片");
        await Js("document.querySelector('#taskNew').click();go('card')");
        await wait("!document.querySelector('#taskSend').disabled && !!document.querySelector('#taskFlow .ideas') && document.querySelector('#taskReference').hidden","多任务 新任务去除原型");
        await Js("sendTask('把这张牌改为3费，升级后1费','instant')");
        await wait("current().cost===3 && current().costUp===-2 && !taskDesk.committing && document.querySelector('#taskFlow').innerText.includes('0 token')","多任务 0 token 本地修改与升级回填");
        await Js("sendTask('新增卡 霜斩 1费 造成8点伤害 获得4点格挡 抽1张牌\\n新增事件 雨巷 获得30金币或离开','instant')");
        await wait("p.items.some(i=>i.zh==='霜斩'&&i.effects.length===3)&&p.items.some(i=>i.zh==='雨巷'&&i.pages[0].choices.length===2)&&!taskDesk.committing","多任务 卡牌与事件一轮应用");
        await check("""
            const q=s=>document.querySelector(s);
            q('#taskFold').click();q('#fastOpen').click();
            q('#fastName').value='试制光刃';q('#fastCost').value='2';q('#fastCostUp').value='-1';
            q('#fastDamage').value='9';q('#fastDamageUp').value='3';q('#fastPreset').value='execute';
            q('#fastPreset').dispatchEvent(new Event('input',{bubbles:true}));q('#fastUp').click();
            return q('#fastPreview').innerText.includes('12') && q('#fastPreview .fastCost').textContent==='1'
            ""","多任务 极速造卡预览升级效果");
        await Task.Delay(390);
        await capture("layout-fast-card");
        await check("""
            const q=s=>document.querySelector(s);q('#fastAdd').click();
            if(page!=='card'||current().zh!=='试制光刃'||!current().postCode.includes('WasTargetKilled')||!dirty)return false;
            const first=current().id;
            q('#fastOpen').click();q('#fastName').value='试制护刃';q('#fastPreset').value='exposed';
            q('#fastPreset').dispatchEvent(new Event('input',{bubbles:true}));q('#fastAdd').click();
            return current().id!==first && current().zh==='试制护刃' && current().preCode.includes('VulnerablePower') && dirty
            ""","多任务 两套机制分别加入画面，不覆盖、不自动保存");
        await Js("window.fastBuild='';post('build').then(r=>window.fastBuild=r.log).catch(e=>window.fastBuild=e.message)");
        await wait("window.fastBuild.length>0","多任务 极速机制构建返回");
        var log=await Js("window.fastBuild");
        if(!log.Contains("0 Error(s)"))throw new InvalidDataException(log);
        Test(true,"多任务 斩杀回能抽牌、易伤格挡、组合卡与事件编译通过");
        await Js("""
            (()=>{const copy=structuredClone(template);copy.id='LaneBench';
              api('save',{project:copy}).then(list=>{ids=list;project(copy);go('card');document.querySelector('[data-task="legacy"]').click()})
            })()
            """);
        await wait("p.id==='LaneBench'&&!document.querySelector('#aiSend').disabled&&!document.querySelector('#assistant').classList.contains('taskView')","多任务 切换到截图中的旧入口");
        await Js("document.querySelector('#aiPrompt').value='停止测试';document.querySelector('#aiSend').click()");
        await wait("workshopAI.running&&!document.querySelector('#aiPrompt').disabled && document.querySelector('#aiSend').textContent.includes('停止')","多任务 旧入口等待时输入框不锁定");
        await check("""
            if(document.querySelector('#edit')?.inert || document.querySelector('#projects').disabled)return false;
            const t=document.querySelector('#aiPrompt');t.value='把这张牌改为2费，升级后1费';
            t.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));return true
            ""","多任务 等待中继续发送至独立栏");
        await wait("current().cost===2&&current().costUp===-1&&!taskDesk.committing&&workshopAI.running","多任务 旧入口仍在生成时新栏可编译并写入");
        await Js("document.querySelector('[data-task=\"legacy\"]').click();document.querySelector('#aiSend').click()");
        await wait("!workshopAI.running&&current().cost===2","多任务 停止旧任务不回退已应用卡牌");
        await Js("document.querySelector('#taskOpen').click();document.querySelector('#taskNew').click()");
        await wait("!!document.querySelector('#taskFlow .ideas')&&!document.querySelector('#taskSend').disabled","多任务 并行草稿栏");
        await Js("document.querySelector('#taskPrompt').value='本栏独立草稿';document.querySelector('[data-task=\"lane:3\"]').click()");
        await wait("document.querySelector('#taskPrompt').value===''&&!document.querySelector('#taskSend').disabled","多任务 各栏草稿独立");
        await Js("sendTask('一层：\\n木铃：立即获得10金币\\n春叶：恢复3点生命\\n朝晖：每回合开始时获得1点格挡\\n云盒：选择全新路线','ancient')");
        await wait("!!document.querySelector('#taskFlow [data-task^=\"apply:\"]')&&document.querySelector('#taskFlow').textContent.includes('3/4')&&!p.items.some(i=>i.zh==='木铃')","多任务 先古预览本地编译，一项待实现，不自动覆盖");
        await capture("layout-ancient-lanes");
        await Js("document.querySelector('[data-task=\"lane:1\"]').click()");
        await wait("document.querySelector('#taskPrompt').value==='本栏独立草稿'","多任务 跨栏返回保留输入");
        await check("""
            return !workshopAI.errors && [...document.querySelectorAll('#assistant,#taskDesk,.taskBody,.taskOptions,#taskFlow')].every(n=>n.scrollWidth<=n.clientWidth+1)
            ""","多任务 无 JS 异常和横向溢出");
    }
}
