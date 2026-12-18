using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using static Maker.Core.Workspace;
namespace Maker.Core;

static partial class Smoke
{
    static readonly string path=Cache("smoke.txt");
    public static void Begin()=>File.WriteAllText(path,"STS2ModMaker / smoke "+DateTime.Now.ToString("O")+"\n");
    public static void Note(string value)=>File.AppendAllText(path,value+"\n");
    static void Test(bool ok,string label)
    {
        if(!ok) throw new InvalidDataException(label);
        Note("PASS "+label);
    }
    public static async Task Run(GameDecompiler g,LocalApiServer api,ModBuilder builder,SmokeGateway gateway)
    {
        Note("REST "+api.Transport+" "+api.Origin);
        StudioFastTests.Run(g);
        Test(true,"多任务 本地卡牌数值、升级、事件前置、四项批量和歧义拦截");
        StudioPatchTests.Run();
        Test(true,"多任务 并发字段合并、冲突拦截、删除授权、保图与独立撤销");
        foreach(string kind in new[]{"card","relic","event","potion","potionPool","character","monster","encounter","power","act","cardPool","relicPool","enum"})
        {
            int count=g.Models.Count(m=>m.Kind==kind);
            Test(count>0,kind+"="+count);
        }
        Test(g.Models.Any(m=>m.Kind=="enum" && m.Full.EndsWith("CardModel+DescriptionPreviewType") && m.Values.Length>0),"嵌套枚举索引");
        Note($"GDPC items={g.Archive.Entries.Count}, scenes={g.Scenes.Length}, cards={g.Cards.Length}, relics={g.Relics.Length}, localization={g.Locales.Count}");
        Test(g.Scenes.Contains("scenes/creature_visuals/leaf_slime_s.tscn") && g.Locales.Any(l=>l.Table=="cards"&&l.Zh!=""&&l.En!=""),"场景结构及双语表");
        var temp=Cache("checks","probe.pck");
        var cn=Encoding.UTF8.GetBytes(Encode(new {title="星芒斩"}));
        var png=Convert.FromBase64String(Artwork.Relic);
        var pck=PckArchive.Pack(temp,new(){["示例/zhs/cards.json"]=cn,["art.png"]=png});
        Test(pck.Read("示例/zhs/cards.json").SequenceEqual(cn)&&pck.Read("art.png").SequenceEqual(png),"中文 JSON + PNG MD5 回读");
        using(var f=File.OpenWrite(temp)){f.Position=pck.Entries["art.png"].Offset;f.WriteByte((byte)(png[0]^1));}
        bool caught=false;
        try {new PckArchive(temp).Read("art.png");}
        catch(InvalidDataException e) when(e.Message.StartsWith("MD5")) {caught=true;}
        Test(caught,"MD5 篡改拦截");
        string runtime=CoreWebView2Environment.GetAvailableBrowserVersionString();
        Test(runtime.Length>0,"WebView2 "+runtime);
        using var http=new HttpClient(new HttpClientHandler{UseProxy=false}) {BaseAddress=new Uri(api.Origin+"/api/")};
        http.DefaultRequestHeaders.Add("X-Studio","1");
        async Task<string> Call(string route,object data,int status=200,string? origin=null)
        {
            using var msg=new HttpRequestMessage(HttpMethod.Post,route){Content=new StringContent(Encode(data),Encoding.UTF8,"application/json")};
            msg.Headers.Add("Origin",origin??api.Origin);
            using var result=await http.SendAsync(msg);
            string text=await result.Content.ReadAsStringAsync();
            if((int)result.StatusCode!=status)throw new Exception(route+" "+result.StatusCode+" "+text);
            return text;
        }
        await MotionChecks(g,builder,(name,data)=>Call(name,data));
        await Call("projects",new{},403,"http://example.invalid");
        await Call("load",new{id="../bad"},400);
        Test(true,"Origin 403 / 非法 ID 400");
        var emptyStore=new ProjectStore(Cache("checks","empty"));
        Test(emptyStore.List().Length==0,"工作台 空目录启动不写示例");
        using(var book=JsonDocument.Parse(await Call("ancientCatalog",new{project=new Project()})))
        {
            var choices=book.RootElement.GetProperty("acts").EnumerateArray().SelectMany(a=>a.GetProperty("options").EnumerateArray()).ToList();
            int ready=choices.Count(o=>o.GetProperty("ready").GetBoolean());
            int links=choices.Sum(o=>o.GetProperty("cards").GetArrayLength());
            Test(choices.Count==27 && ready==27 && links==4,$"工作台 先古设计 {choices.Count} 可用 {ready} 关联卡 {links}");
            var hosts=book.RootElement.GetProperty("originals").EnumerateArray().ToList();
            Test(hosts.Count>=8 && hosts.All(o=>o.GetProperty("options").GetArrayLength()>0),"工作台 原版先古静态选项 "+string.Join(", ",hosts.Select(o=>o.GetProperty("id").GetString()+":"+o.GetProperty("options").GetArrayLength())));
        }
        var sample=Defaults.Showcase();
        await Call("save",new{project=sample});
        var scratch=new Project{Id="ApiCheck",Name="自动化测试"};
        await Call("save",new{project=scratch});
        var loaded=Decode<Project>(await Call("load",new{id=scratch.Id}));
        Test(loaded.Name==scratch.Name,"项目写入与读回");
        await Call("save",new{project=scratch});
        await Call("delete",new{id=scratch.Id});
        await Call("deploy",new{project=sample},400);
        var blocked=await Call("ancientPlay",new{},400);
        Test(blocked.Contains("自检禁止系统操作和部署"),"工作台 隔离自检禁止一键替换及启动游戏");
        var fullSet=await builder.Build(AncientPlay.Compose(new Project()),true);
        Test(fullSet.Files.Count==3 && fullSet.Log.Contains("31 个主模型、2 个附属能力"),"工作台 三章整包 27 遗物 + 4 关联卡 + 2 能力");
        await VerifyAncientEdits(g,fullSet);
        var full=g.Resolve("card","StrikeIronclad").Full;
        Test(Decode<string>(await Call("source",new{full})).Contains("class StrikeIronclad"),"ilspycmd -t "+full);
        var clone=Decode<Item>(await Call("clone",new{full}));
        Test(clone.Cost==1 && clone.Effects[0].Amount==6 && clone.Effects[0].Up==3 && clone.Art.Length>0,"克隆费用、伤害 6→9、贴图引用");
        foreach(var (k,n) in new[]{("relic","Anchor"),("event","WhisperingHollow"),("monster","LeafSlimeS"),("encounter","FogmogNormal")})
        {
            var item=Decode<Item>(await Call("clone",new{full=g.Resolve(k,n).Full}));
            if(k=="event") Test(item.Pages[0].Choices.Any(c=>c.Next>0 && c.Effects.Count>0),"事件参数与跳转提取");
            Test(item.Kind==k && item.Effects.Count+item.Pages.Count+item.Moves.Count+item.Team.Count>0,"结构克隆 "+k);
        }
        var loc=await Call("search",new{kind="loc",query="STRENGTH_POWER.title",offset=0});
        Test(loc.Contains("力量") && loc.Contains("Strength"),"双语能力检索");
        Test((await Call("search",new{kind="path",query="leaf_slime_s.tscn",offset=0})).Contains("creature_visuals"),"场景路径检索");
        Test((await Call("texture",new{art=clone.Art})).Contains("data"),"游戏内图像就地读取");
        Test((await Call("preview",new{project=sample})).Contains("OnPlay"),"C# 实时预览");
        var result=Decode<BuildResult>(await Call("build",new{project=sample}));
        Note(result.Log);
        Test(result.Folder==Cache("checks","dist",sample.Id),"自检构建隔离，不覆盖工作台已导出的示例");
        Test(result.Files.Count==3 && result.Types.Length==11 && result.Log.Contains("0 Warning(s)") && result.Log.Contains("0 Error(s)"),
            "net9.0 元数据 "+string.Join(", ",result.Types));
        var bundle=new PckArchive(Path.Combine(result.Folder,result.Id+".pck"));
        Test(bundle.Entries.Count==20 && bundle.Text(result.Id+"/localization/zhs/cards.json").Contains("星芒斩"),"七类双语表与原创插画");
        await RosterChecks(g,builder,(route,data)=>Call(route,data));
        await Matrix(builder);
        await Call("codex/chat",new{id=sample.Id},403,"http://example.invalid");
        await MigrationChecks((route,data)=>Call(route,data));
        await QueueCheck((route,data)=>Call(route,data));
        await CodexSmoke.Run(g,(route,data)=>Call(route,data));
        await AbilityChecks(g,builder,(route,data)=>Call(route,data));
        await VariableChecks(g,(route,data)=>Call(route,data));
        await BatchChecks(g,(route,data)=>Call(route,data));
        await EventChecks((route,data)=>Call(route,data),false);
        await ProviderChecks(g,gateway,(route,data)=>Call(route,data));
        var denied=await Call("deploy",new{project=sample},400);
        Test(denied.Contains("自检禁止部署"),"个人模式：自检中即使构建通过也禁止直接部署");
    }

    static async Task Matrix(ModBuilder builder)
    {
        var p=Defaults.Sample();
        p.Id="EffectCheck";
        var c=p.Items[0];
        c.CostUp=-1;
        c.Keywords=["Exhaust","Retain"];
        c.Effects.AddRange([new(){Op="draw"},new(){Op="energy"},new(){Op="aoe"},new(){Op="power",Ref="StrengthPower"},
            new(){Op="power",Ref="VulnerablePower",Aim="enemy"},new(){Op="heal"},new(){Op="loseHp"},new(){Op="spawn",Ref="@Beacon"},new(){Op="code",Code="await Task.CompletedTask;"}]);
        var choice=p.Items[2].Pages[0].Choices[0];
        foreach(var op in new[]{"loseHp","maxHp","loseMaxHp","randomCard","randomRelic","upgrade","remove"})choice.Effects.Add(new(){Op=op,Amount=1});
        choice.Effects.AddRange([new(){Op="card",Ref="@Beacon"},new(){Op="relic",Ref="@Chime"},new(){Op="fight",Ref="@NightWatch"}]);
        p.Items[3].Pattern="opener";p.Items[3].Png=Artwork.Relic;p.Items[3].Moves[0].Debuff="WeakPower";
        p.Items[4].Room="Boss";p.Items[4].Acts=["Overgrowth","Hive"];p.Items[4].Team.Add("LeafSlimeS");
        foreach(string hook in new[]{"AfterPlayerTurnStart","AfterCardPlayed","AfterCombatEnd","AfterObtained","AfterRoomEntered"})
            p.Items.Add(new(){Kind="relic",Id=hook,Hook=hook,Pool="SharedRelicPool",Effects=[new(){Op="heal"}]});
        var result=await builder.Build(p,true);
        Test(result.Log.Contains("0 Warning(s)") && result.Log.Contains("0 Error(s)"),"扩展积木、六类钩子、Boss、多章节、起手分支编译");
    }
    public static async Task Ui(WebView2 view,string mockUrl)
    {
        string state="";
        for(int n=0;n<100;n++)
        {
            state=await view.ExecuteScriptAsync("document.body.dataset.ready");
            if(state=="\"ok\"")break;
            await Task.Delay(150);
        }
        Test(state=="\"ok\"","SPA 初始化 "+await view.ExecuteScriptAsync("document.body.innerText.slice(0,140)"));
        async Task Capture(string name)
        {
            await using var image=File.Create(Cache(name+".png"));
            await view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,image);
        }
        async Task Viewport(int w,int h)
        {
            view.Size=new Size(w,h);
            // Capture at native 1:1 pixels. Stress the other exact CSS widths independently of Windows DPI rounding.
            if(w==1440)
            {
                await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride","{}");
                view.ZoomFactor=96d/view.DeviceDpi;
            }
            else
            {
                view.ZoomFactor=1;
                await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",
                    Encode(new {width=w,height=h,deviceScaleFactor=1,mobile=false}));
            }
            await Task.Delay(350);
            var actual=await view.ExecuteScriptAsync("[innerWidth,innerHeight,devicePixelRatio]");
            Note($"WebView2 控件 {view.Size} 缩放 {view.ZoomFactor:F3} 实际 {actual}");
            Test(await view.ExecuteScriptAsync($"innerWidth==={w}&&innerHeight==={h}")=="true","WebView2 视口 "+w+"×"+h);
        }
        async Task Layout(bool opened)
        {
            await Task.Delay(320);
            var result=await view.ExecuteScriptAsync("""
                (()=>{
                 const rect=s=>document.querySelector(s).getBoundingClientRect();
                 const main=rect('#main'),panel=rect('#assistant'),bar=rect('#aiPrompt'),submit=rect('#aiSend');
                 const edit=rect('#edit'),preview=rect('.preview'),stage=rect('#stage'),card=rect('.card');
                 const overflow=[...document.querySelectorAll('html,body,header,#workspace,#top,#main,#edit,.preview,#viewBar,#assistant,.aiTop,.aiCompose,#aiFeed,.aiActions')].filter(n=>n.clientWidth&&n.scrollWidth>n.clientWidth+1);
                 const open=document.querySelector('#assistant').dataset.expanded==='true';
                 if(overflow.length)return '横向溢出 '+overflow.map(n=>[n.id||n.className,n.clientWidth,n.scrollWidth]);
                 if(Math.abs(main.right-innerWidth)>1||Math.abs(main.left-panel.left)>1||Math.abs(main.right-panel.right)>1||
                    Math.abs(main.bottom-panel.top)>1||edit.width<main.width*.48||preview.width<main.width*.33||edit.right>preview.left+1)
                    return ['列宽',main,edit,preview,panel].map(r=>r.toJSON?r.toJSON():r);
                 if(bar.width<panel.width*.90||bar.height<108||submit.bottom>bar.top||submit.right>panel.right||bar.top<panel.top||bar.bottom>panel.bottom||
                    (!open&&panel.height!==180)||(open&&(panel.height<300||panel.height>382)))
                    return ['指令条',bar.toJSON(),submit.toJSON(),panel.toJSON()];
                 if(card.height<207||card.top<stage.top-1||card.bottom>stage.bottom+1||stage.bottom>main.bottom+1)
                    return ['卡面',card.toJSON(),stage.toJSON(),main.toJSON()];
                 if(open) {
                    if(new Set([...document.querySelectorAll('.aiIdeas button')].map(b=>b.offsetTop)).size>1)return '灵感卡片未成行';
                    if(edit.width!==window.baselineWidth)return '开合时编辑器宽度改变';
                 } else window.baselineWidth=edit.width;
                 return open?'expanded':'collapsed';
                })()
                """);
            var mode=opened?"expanded":"collapsed";
            Test(result==Encode(mode),"Codex 主工作区无挤压、卡面完整与无横向溢出 "+mode+" "+result);
        }
        async Task Overview(bool screenshot=false)
        {
            await Task.Delay(300);
            await CheckUi("""
                const q=s=>document.querySelector(s),all=s=>Array.from(document.querySelectorAll(s));
                const fields=all('.pillar'),draft=q('#aiPrompt'),style=getComputedStyle(draft);
                const lanes=fields.map(el=>el.getBoundingClientRect());
                if(fields.map(el=>el.dataset.kind).join(',')!=='card,relic,event,potion,character'||fields.some(el=>!el.querySelector('.overviewItem')))return '五类示例不全';
                const overflow=all('html,body,header,#nav,#workspace,#main,.overview,.overviewBar,.pillars,.pillar,.pillarList,.extraStrip,#assistant,.aiTop,.aiCompose,#aiPrompt').filter(el=>el.scrollWidth>el.clientWidth+1);
                if(overflow.length)return overflow.map(n=>[n.className||n.id,n.clientWidth,n.scrollWidth]);
                if(lanes.some((r,k)=>r.width<150||r.top!==lanes[0].top||k>0&&lanes[k-1].right>r.left))return lanes;
                if(draft.clientHeight<108 || draft.clientWidth<.9*q('#main').clientWidth || parseFloat(style.fontSize)<14 || parseFloat(style.lineHeight)<22)return [draft.clientWidth,draft.clientHeight];
                draft.value=['新增一个角色，使用铁甲战士的战斗骨骼。','初始生命 80，100 金币，3 能量。','起手携带两张自制牌。','每回合抽牌后获得格挡。'].join('\n');
                draft.dispatchEvent(new Event('input',{bubbles:true}));
                const ok=draft.scrollHeight<=draft.clientHeight+1&&draft.scrollWidth<=draft.clientWidth+1,metrics=[draft.clientHeight,draft.scrollHeight,draft.scrollWidth,workshopAI.errors];
                draft.value='';draft.dispatchEvent(new Event('input',{bubbles:true}));
                return ok&&workshopAI.errors===0 || metrics;
                ""","五栏总览与四行需求框同屏 "+await view.ExecuteScriptAsync("[innerWidth,innerHeight,document.querySelector('#aiPrompt').clientWidth,document.querySelector('#aiPrompt').clientHeight]"));
            if(screenshot)
            {
                await Task.Delay(420);
                await Capture("layout-overview-5cols");
                await CheckUi("""
                    const selected=document.querySelector('.pillar[data-kind=character] [data-act^="artEntry:"]');
                    selected.click();
                    return page==='character' && !!document.querySelector('.dropPng');
                    ""","角色快捷换图入口");
                await WaitUi("!!document.querySelector('#artwork.alert')","角色换图定位");
                await CheckUi("""
                    const count=current().startingDeck.length;
                    document.querySelector('[data-act="startAdd:startingDeck:card"]').click();
                    document.querySelector('[data-act="pickOne:0"]').click();
                    const added=current().startingDeck.length===count+1 && current().startingDeck.at(-1)==='@Beacon';
                    document.querySelector('[data-act="minus:items.'+at+'.startingDeck:'+count+'"]').click();
                    go('potion');
                    const select=document.querySelector('[data-bind$=".pool"]');
                    select.value='@Keeper';select.dispatchEvent(new Event('change',{bubbles:true}));
                    const bound=current().pool==='@Keeper';
                    document.querySelector('[data-ai="art"].artJump').click();
                    const data=new DataTransfer();
                    data.items.add(new File([Uint8Array.from(atob(p.items[1].png),c=>c.charCodeAt(0))],'upload.png',{type:'image/png'}));
                    document.querySelector('.potionTip').dispatchEvent(new DragEvent('drop',{dataTransfer:data,bubbles:true,cancelable:true}));
                    return bound&&added&&document.querySelector('.potionTip').innerText.includes('守灯人');
                    ""","药水角色换图、起始牌组选取与自定义池");
                await WaitUi("current().png===p.items[1].png && !!document.querySelector('.potionTip img')","药水预览拖放自定义 PNG");
                await view.ExecuteScriptAsync("project(structuredClone(template))");
                await WaitUi("!document.querySelector('#toast').classList.contains('visible')","药水编辑提示结束");

                await CheckUi("""
                    const search=document.querySelector('#overviewFilter');search.value='液态星辉';search.dispatchEvent(new Event('input',{bubbles:true}));
                    const visible=document.querySelectorAll('.overviewItem:not([hidden])').length;
                    search.value='';search.dispatchEvent(new Event('input',{bubbles:true}));
                    return visible===1&&document.querySelectorAll('.overviewItem:not([hidden])').length===5;
                    ""","五栏过滤与恢复");
            }
            foreach(string kind in new[]{"potion","character","event","relic","card"})
            {
                await CheckUi("""
                    const kind=KIND;
                    document.querySelector('.pillar[data-kind="'+kind+'"] .entryBody').click();
                    const tab=document.querySelector('.entryTab.on');
                    if(!tab?.querySelector('.thumb')||page!==kind||!document.querySelector('#stage').innerText.includes(current().zh))return [kind,page];
                    const pool=document.querySelector('[data-bind$=".pool"]');
                    if(['card','relic','potion'].includes(kind)&&!pool.querySelector('option[value="@Keeper"]'))return '缺少专属池';
                    return !workshopAI.errors;
                    """.Replace("KIND",Encode(kind)),"五栏直达 "+kind);
                if(screenshot&&kind is "potion" or "character")
                {
                    await WaitUi("document.querySelector('#source').innerText.includes('"+(kind=="potion"?"OnUse":"StartingDeck")+"')","专属源码与预览 "+kind);
                    if(kind=="character")
                    {
                        await Task.Delay(380);
                        await Capture("layout-potion-character");
                    }
                }
                if(kind!="card")await view.ExecuteScriptAsync("document.querySelector('[data-act=\"go:overview\"]').click()");
            }
        }
        view.Dock=DockStyle.None;
        await Viewport(1440,900);
        await WorkbenchUi(view,WaitUi,CheckUi,Capture,Viewport);
        await WaitUi("!!document.querySelector('.pillars') && !!document.querySelector('#aiEffort').value","从创作首页返回五栏总览");
        await WaitUi("document.querySelector('#taskPrompt').clientWidth>400&&!document.querySelector('#taskSend').disabled","多任务 启动默认进入本机 Codex 输入框");
        await Capture("layout-codex-home");
        await view.ExecuteScriptAsync("taskDesk.leave();workshopAI.openDock(false)");
        async Task SelectProject(string id)
        {
            await view.ExecuteScriptAsync("(()=>{const s=document.querySelector('#projects');s.value="+Encode(id)+";s.dispatchEvent(new Event('change',{bubbles:true}));})()");
            await WaitUi("p.id==="+Encode(id)+" && page==='overview'","切换隔离工程 "+id);
        }
        await CheckUi("""
            const q=s=>document.querySelector(s);
            return document.body.dataset.mode==='simple' && q('#developerToggle').getAttribute('aria-pressed')==='false'
              && [...q('#aiEffort').options].map(o=>o.text).join('、')==='极速、均衡、深度、强力、超深、极致、默认' && q('#aiPrompt').clientHeight>=108
              && !q('.entryBody>small') && !q('#source') && !workshopAI.errors;
            ""","默认中文成果模式、隐藏英文与四行需求框");
        await SelectProject("MotionStudio");
        await CheckUi("""
            const q=s=>document.querySelector(s);
            for(const [kind,count] of Object.entries({card:4,relic:3,potion:3,character:4})){
              q('[data-go='+kind+']').click();
              if(document.querySelectorAll('[data-part]').length!==count)return kind;
              for(let n=0;n<count;n++){
                q('[data-part="'+n+'"]').click();
                if(!q('[data-part="'+n+'"][aria-pressed=true]')||q('#source,.codeSlots')||q('#edit').scrollWidth>q('#edit').clientWidth+1)return kind+n;
                if(kind==='card'&&n===2){
                  q('[data-phase="1"]').click();if(!q('.phaseText'))return '触发后';
                  q('[data-phase="2"]').click();if(!q('[data-act=attachPower]'))return '附属能力'
                }
                if(kind==='relic'&&n===1&&document.querySelectorAll('[data-timing]').length!==8)return '时机'
              }
            }
            q('[data-part="1"]').click();q('.demos [data-slot=attack]').click();
            if(!q('#motionPlayer')||!q('[data-folder=open]')||!q('[data-folder=read]')||!q('[data-tune=scale]'))return q('#main').innerText;
            q('[data-folder=read]').click();return !workshopAI.errors;
            ""","分标签与动画工作台");
        await WaitUi("document.querySelector('#toast').textContent.includes('已同步文件夹') && +document.querySelector('#motionPlayer').dataset.draws>=3","真实画布多帧播放与文件夹同步");
        await CheckUi("""
            const q=s=>document.querySelector(s);
            q('.demos [data-slot=idle]').click();
            q('[data-play]').click();if(q('[data-play]').innerText!=='播放')return '暂停';
            q('[data-play]').click();
            return q('[data-tune=fps]').value==='5' && document.querySelectorAll('.film').length===2 && !workshopAI.errors;
            ""","切换待机与暂停恢复");
        await WaitUi("!document.querySelector('#toast.visible')","动画舞台无浮层遮挡");
        await Task.Delay(300);
        await Capture("layout-char-anim");
        await view.ExecuteScriptAsync("document.querySelector('[data-act=save]').click()");
        await WaitUi("!dirty","保存隔离动画素材工程");
        await SelectProject("EventRoutes");
        foreach(var (width,height) in new[]{(1280,720),(1440,900)})
        {
            await Viewport(width,height);
            await CheckUi("""
                const q=s=>document.querySelector(s);
                for(const key of ['overview','links','event','card','relic','potion','character','monster','encounter','settings','library','build','overview']){
                  q(key==='links'?'[data-act="view:links"]':'[data-go="'+key+'"]').click();
                  if(q('#source,.inspectTabs,.codeSlots,[data-bind$=".id"],[data-bind$=".en"],[data-bind$=".descEn"],[data-bind$="Code"],[data-bind$="Expr"],[data-bind$=".expr"]'))
                    return ['开发项外露',key];
                  for(const el of document.querySelectorAll('#main,#top,#edit,.heading,.editorSplit,#stage,#assistant,.aiTop,.overviewBar,.pillar,.relationLane,.routeNode,.trialRows,.trialChoice')){
                    if(el.clientWidth&&el.scrollWidth>el.clientWidth+1)return [key,el.id||el.className,el.scrollWidth,el.clientWidth]
                  }
                }
                return !workshopAI.errors || q('#toast').textContent;
                ""","精简界面全栏目无横向溢出与代码字段 "+width);
        }
        await CheckUi("""
            const q=s=>document.querySelector(s);
            const beacon=q('.pillar[data-kind="card"] .overviewItem');
            beacon.dispatchEvent(new MouseEvent('mouseover',{bubbles:true}));
            const linked=q('.pillar[data-kind="event"] .overviewItem.linked');
            beacon.dispatchEvent(new MouseEvent('mouseout',{bubbles:true}));
            if(!linked||!beacon.querySelector('[data-node="OldPier"]'))return '总览引用与悬停';
            q('[data-act="view:links"]').click();
            const seen=new Set(),roles=new Set();
            for(const lane of ['角色脉络','事件脉络','机制联动','独立条目','全部']){
             q('[data-act="lane:'+lane+'"]').click();
             for(const id of [...document.querySelectorAll('.railItem')].map(b=>b.dataset.center)){
               q('[data-center="'+id+'"]').click();
               if(document.querySelectorAll('.relationLane .hub').length!==1||!q('.hub [data-node="'+id+'"]'))return lane+id;
               seen.add(id);
               for(const b of document.querySelectorAll('.flowCol [data-node]'))roles.add(b.innerText)
             }
            }
            q('[data-act="lane:事件脉络"]').click();
            q('[data-center="OldPier"]').click();
            return ['Keeper','OldPier','Beacon','Stardew','Chime','Starlight','NightWatch','Mistling'].every(id=>seen.has(id)) &&
             ['初始牌组','专属药水','分支奖励','出现需要','施加状态'].every(t=>[...roles].some(s=>s.includes(t)))&&
             !!q('.mapRow [data-node="Beacon"]')&&!q('.mapRow [data-node="LowTide"]');
            ""","关联脉络双向引用、悬停、泳道筛选与独立条目");
        await WaitUi("!document.querySelector('#toast.visible')","脉络看板无浮层遮挡");
        await Task.Delay(350);
        await Capture("layout-relations");
        await Capture("layout-focus-relations");
        await CheckUi("""
            const q=s=>document.querySelector(s);
            q('.mapRow [data-node="Beacon"]').click();
            const visual=q('.resultVisual .card'),draft=q('#aiPrompt');
            if(!visual||!q('.relatedPanel [data-node="OldPier"]')||!q('.outcomes')||!q('.previewDrop')||!q('[data-tokens]'))return q('#main').innerText;
            const h=visual.getBoundingClientRect().height;
            return !q('#source')&&!/C#|\.cs|diff\(\)|Damage|Block|模型 ID|英文名称|源码预览|DynamicVar/.test(q('#main').innerText)
             && h>=340 && draft.clientHeight>=108 && draft.clientWidth>q('#main').clientWidth*.90 || [h,draft.clientHeight,q('#main').innerText]
            ""","纯中文超大卡面与反向关联跳转");
        await Task.Delay(360);
        await Capture("layout-simple-card");
        await CheckUi("""
            const q=s=>document.querySelector(s);
            q('.relatedPanel [data-node="OldPier"]').click();
            if(document.querySelectorAll('.routePage').length!==1||!q('.routeLine [data-node="Chime"]'))return q('#main').innerText;
            q('[data-part="0"]').click();
            if(!q('#spawnSummary')||!q('.healthLabel.warn')||!q('[data-bind$=".spawn.minFloor"]').offsetWidth||q('.routePage'))return '出现条件';
            q('[data-part="2"]').click();
            if(!q('#artwork')||!q('.relatedPanel')||!q('.trial'))return '插画与关联';
            q('[data-part="1"]').click();
            q('[data-screen].mini[data-screen="1"]').click();
            if(!q('.routePage[data-screen="1"]')||q('.routePage[data-screen="0"]'))return '切屏';
            q('.mini[data-screen="0"]').click();
            q('.choiceEditor summary').click();q('.gateEditor summary').click();
            if(!q('[data-bind$=".needHp"]').offsetWidth||q('[data-bind$=".needExpr"]'))return '门槛编辑';
            const cards=document.querySelectorAll('.choiceEditor');cards[1].open=true;
            if(cards[0].open||!cards[1].open)return '手风琴选项';
            cards[1].open=false;
            return !!q('#spawnVerdict.skipped') && q('.trialChoice').disabled && q('.trialChoice').innerText.includes('80 金币')
                && !!q('.hiddenCount') && !q('[data-act="branch:1"]') && !!q('[data-act="escapeEvent"]') && !!q('.trial');
            ""","事件脉络门槛、分支体检、条件锁定隐藏与全锁离开");
        await Task.Delay(420);
        await Capture("layout-event-preconditions");
        await CheckUi("""
            const q=s=>document.querySelector(s);
            function adjust(k,v){
              const el=q('[data-sim="'+k+'"]');
              el.value=v;el.dispatchEvent(new Event('input',{bubbles:true}))
            }
            adjust('floor',6);adjust('hp',46);
            q('[data-sim="relic"][value="@Chime"]').click();
            if(!q('#spawnVerdict.skipped')?.innerText.includes('生命高于'))return '生命门槛';
            adjust('hp',45);if(!q('#spawnVerdict.eligible'))return '百分比边界';
            adjust('floor',8);if(!q('#spawnVerdict.skipped'))return '附加判断';
            adjust('floor',6);adjust('gold',90);adjust('character','@Keeper');
            return !!q('#spawnVerdict.eligible')&&!q('.hiddenCount')&&!q('.escape')&&
                !q('[data-act="branch:0"]').disabled&&!q('[data-act="branch:1"]').disabled&&!workshopAI.errors;
            ""","实战预演出现判定、持有遗物、生命边界、解锁与隐藏显现");
        await Task.Delay(360);
        await Capture("layout-event-flow");
        await Capture("layout-tabs-event");
        await CheckUi("""
            const q=s=>document.querySelector(s);
            q('[data-act="branch:0"]').click();
            if(sim.hp!==39||!sim.card.has('@Beacon')||!q('#stage').innerText.includes('星光落在'))return '跳转与奖惩';
            q('.routeLine [data-node="Chime"]').click();
            if(current().id!=='Chime')return '遗物跳转';
            q('.relatedPanel [data-node="OldPier"]').click();
            q('[data-act="escapeEvent"]').click();
            if(!q('#trialOutcome').innerText.includes('继续前行'))return '安全离开';
            q('.routeLine [data-node="Beacon"]').click();
            if(current().id!=='Beacon')return '卡牌跳转';
            q('#developerToggle').click();
            return localStorage.getItem('sts2.advanced')==='true' && !!q('#source') &&
              !!q('[data-bind$=".en"]') && !!q('[data-bind$=".id"]') && !!q('[data-bind$=".preCode"]') && !!q('.codeSlots');
            ""","事件奖励跳转与高级源码恢复双语、标识和逻辑");
        await WaitUi("document.querySelector('#source').innerText.includes('OnPlay')","高级源码重新生成");
        await CheckUi("""
            document.querySelector('[data-go=event]').click();
            return !!document.querySelector('[data-bind$=".spawn.expr"]') && !!document.querySelector('[data-bind$=".needExpr"]')
                && !!document.querySelector('[data-bind$=".lockedEn"]') && !workshopAI.errors;
            ""","事件高级表达式、双语锁定编辑与零脚本错误");
        await WaitUi("document.querySelector('#source').innerText.includes('IsAllowed(IRunState')","事件前置源码预览");
        await SelectProject("StarterShowcaseMod");
        await Overview(true);
        await CheckUi("""
            const dock=document.querySelector('#assistant'),draft=document.querySelector('#aiPrompt'),grip=document.querySelector('#aiGrip');
            grip.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowUp'}));
            const ok=localStorage.getItem('sts2.draftHeight')==='200';
            grip.dispatchEvent(new MouseEvent('dblclick'));
            document.querySelector('#aiMin').click();
            return ok &&dock.classList.contains('minimized')&&!draft.offsetHeight;
            ""","多行模式自由拉高与最小化");
        await view.ExecuteScriptAsync("document.dispatchEvent(new KeyboardEvent('keydown',{key:'k',ctrlKey:true,bubbles:true}))");
        await Task.Delay(300);
        await WaitUi("!!document.querySelector('.card') && !!document.querySelector('#aiEffort').value","Codex 初始编辑器与档位");
        await CheckUi("""
            const input=document.querySelector('#aiPrompt');
            return document.querySelector('#assistant').dataset.expanded==='false' && input.offsetWidth>300 &&
             document.querySelector('#aiTarget').textContent.includes('星芒斩') && document.querySelector('#aiExpand').offsetWidth>0;
            ""","Codex 默认底部极速指令条可见");
        await Layout(false);
        await Capture("layout-collapsed");
        await Capture("workspace");
        await CheckUi("""
            document.dispatchEvent(new KeyboardEvent('keydown',{key:'k',ctrlKey:true,bubbles:true,cancelable:true}));
            return document.activeElement.id==='aiPrompt'&&document.querySelector('#assistant').dataset.expanded==='false';
            ""","Codex Ctrl+K 收起态输入聚焦");
        await view.ExecuteScriptAsync("document.querySelector('#aiToggle').click()");
        await WaitUi("document.querySelector('#assistant').dataset.ready==='true' && document.querySelectorAll('.aiIdeas button').length===4","Codex 面板与四个灵感提示词");
        await Layout(true);
        await CheckUi("""
            document.querySelector('[data-act="inspect:code"]').click();
            const code=document.querySelector('#source');
            const shown=code.clientHeight>250&&code.scrollWidth<=code.clientWidth+1&&document.querySelector('#stage').offsetHeight===0;
            document.querySelector('[data-act="inspect:live"]').click();
            return shown && document.querySelector('#stage').offsetHeight>250;
            ""","Codex 实时预览与可读源码切换");
        await CheckUi("""
            const dock=document.querySelector('#assistant'),grip=document.querySelector('#aiGrip');
            function drag(dy){
             let y=grip.getBoundingClientRect().top+3;
             grip.dispatchEvent(new PointerEvent('pointerdown',{pointerId:6,clientY:y,bubbles:true}));
             document.dispatchEvent(new PointerEvent('pointermove',{pointerId:6,clientY:y+dy,bubbles:true}));
             document.dispatchEvent(new PointerEvent('pointerup',{pointerId:6,clientY:y+dy,bubbles:true}));
             return dock.offsetHeight;
            }
            const values=[drag(1000),drag(-1000),drag(230),localStorage.getItem('sts2.dockHeight')];
            return values[0]===180 && values[1]===Math.floor(innerHeight*.70) && values[2]===400 &&
             values[3]==='400' && !document.body.classList.contains('dragDock') || values;
            ""","Codex 拖拽手柄、180px 到 70% 限位与高度记忆");
        await view.ExecuteScriptAsync("document.querySelector('#aiClose').click()");
        await Task.Delay(300);
        await CheckUi("return document.querySelector('#assistant').offsetHeight===180&&workshopAI.errors===0","Codex 收起为输入条，无重载前脚本错误");
        await view.ExecuteScriptAsync("document.body.dataset.ready='reload'");
        view.CoreWebView2.Reload();
        await WaitUi("document.body?.dataset.ready==='ok' && localStorage.getItem('sts2.dockHeight')==='400'","Codex 刷新后高度记忆仍有效");
        await view.ExecuteScriptAsync("document.querySelector('#aiExpand').click()");
        await WaitUi("document.querySelector('#assistant').offsetHeight===400","Codex 展开历史复用拖拽高度");
        await view.ExecuteScriptAsync("document.querySelector('#aiSize').click()");
        await WaitUi("document.querySelector('#assistant').offsetHeight===360","Codex 标准高度");
        await view.ExecuteScriptAsync("document.querySelector('#aiSize').click()");
        await WaitUi("document.querySelector('#assistant').offsetHeight>470","Codex 放大高度");
        await view.ExecuteScriptAsync("document.querySelector('#aiGrip').dispatchEvent(new MouseEvent('dblclick'));document.querySelector('#aiPrefs').click()");
        await Task.Delay(300);
        await CheckUi("""
            const root=document.querySelector('#aiSettings');
            if(root.hidden||root.scrollHeight>root.clientHeight+1||root.scrollWidth>root.clientWidth+1)return false;
            document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape'}));
            const active=root.hidden&&document.querySelector('#assistant').dataset.expanded==='true';
            document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape'}));
            return active&&document.querySelector('#assistant').dataset.expanded==='false';
            ""","Codex 紧凑设置与 Esc 分层收起");
        foreach(var (w,h) in new[]{(1280,720),(1920,1080)})
        {
            await Viewport(w,h);
            await view.ExecuteScriptAsync("go('overview')");
            await Overview();
            await Layout(false);
            await view.ExecuteScriptAsync("document.querySelector('#aiToggle').click()");
            await Layout(true);
            await CheckUi("""
                for(const page of ['settings','relic','event','potion','character','monster','encounter','library','build','card']){
                  document.querySelector('[data-go="'+page+'"]').click();
                  for(const n of document.querySelectorAll('#main,.editorSplit,.editStack,.heading,.preview,#viewBar,#edit,#assistant,#top')){
                    if(n.clientWidth&&n.scrollWidth>n.clientWidth+1)return [page,n.id||n.className,n.clientWidth,n.scrollWidth];
                  }
                }
                return true;
                ""","Codex 各制作器与工具面板无横向溢出 "+w);
            await view.ExecuteScriptAsync("document.querySelector('#aiToggle').click()");
        }
        var host=view.FindForm()!;
        await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride","{}");
        view.Dock=DockStyle.Fill;
        host.WindowState=FormWindowState.Maximized;
        await Task.Delay(300);
        view.ZoomFactor=Math.Clamp(view.ClientSize.Width/1440d*96d/view.DeviceDpi,0.65,1.0);
        await Task.Delay(300);
        await view.ExecuteScriptAsync("go('overview')");
        await Overview();
        Test(host.WindowState==FormWindowState.Maximized,"WebView2 最大化 "+await view.ExecuteScriptAsync("[innerWidth,innerHeight]"));
        await Layout(false);
        await view.ExecuteScriptAsync("document.querySelector('#aiToggle').click()");
        await Layout(true);
        await view.ExecuteScriptAsync("document.querySelector('#aiToggle').click()");
        host.WindowState=FormWindowState.Normal;
        view.Dock=DockStyle.None;
        await Viewport(1440,900);
        async Task CheckUi(string script,string label)
        {
            string value=await view.ExecuteScriptAsync("(()=>{"+script+"})()");
            if(value!="true")await Capture("layout-failure");
            Test(value=="true",label+" "+value);
        }
        await CheckUi("""
            document.querySelector('[data-act="up"]').click();
            const card=document.querySelector('.card.up');
            return card.innerText.includes('11') && card.innerText.includes('5');
            ""","预览切换升级 11 / 5");
        await CheckUi("""
            const damage=document.querySelector('[data-bind="items.0.effects.0.amount"]');
            damage.value='17';damage.dispatchEvent(new Event('input',{bubbles:true}));
            return document.querySelector('.rules').innerText.includes('20');
            ""","可视化编辑数值联动");
        await Task.Delay(650);
        await CheckUi("return document.querySelector('#source').innerText.includes('17m')","实时源码更新");
        await CheckUi("""
            window.preVars=structuredClone(current());
            document.querySelector('[data-act="addVar"]').click();
            const edit=(key,value)=>{
             const el=document.querySelector('[data-bind="items.0.'+key+'"]');
             el.value=value;el.dispatchEvent(new Event('input',{bubbles:true}));
            };
            edit('vars.0.amount','3');edit('vars.0.up','2');
            edit('desc','造成 {Damage:diff()} 点伤害。\n额外获得 ');
            edit('descEn','Deal {Damage} damage. Bonus: ');
            for(const field of ['desc','descEn']){
             const el=document.querySelector('[data-bind="items.0.'+field+'"]');
             el.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true}));
             el.focus();el.setSelectionRange(el.value.length,el.value.length);
             document.querySelector('#varChips [data-act="insert:Bonus"]').click();
             if(!el.value.endsWith('{Bonus:diff()}'))return [field,el.value,focusText,workshopAI.errors];
            }
            edit('desc',current().desc+' 点格挡。');
            edit('descEn',current().descEn.replace('{Bonus:diff()}','{Bonus}'));
            const effect=document.querySelector('[data-bind="items.0.effects.1.var"]');
            effect.value='Bonus';effect.dispatchEvent(new Event('change',{bubbles:true}));
            document.querySelector('[data-act="down"]').click();
            const value=()=>document.querySelector('.rules b[data-variable="Bonus"]').innerText;
            if(value()!=='3'||current().effects[1].var!=='Bonus')return ['未升级',value(),current().effects[1].var,workshopAI.errors];
            document.querySelector('[data-act="lang"]').click();
            if(value()!=='3')return ['英文',value(),lang];
            document.querySelector('[data-act="lang"]').click();
            document.querySelector('[data-act="up"]').click();
            const panel=document.querySelector('.varRow').closest('.pane'),editor=document.querySelector('#edit');
            editor.scrollTop+=panel.getBoundingClientRect().top-editor.getBoundingClientRect().top-2;
            return value()==='5'&&getComputedStyle(document.querySelector('.card.up b[data-variable="Bonus"]')).color==='rgb(128, 239, 199)'&&
              editor.scrollWidth<=editor.clientWidth+1 || ['升级',value(),getComputedStyle(document.querySelector('.card.up b[data-variable="Bonus"]')).color,editor.scrollWidth,editor.clientWidth,workshopAI.errors];
            ""","WebView2 自定义变量 Bonus 3→5、双语插入、积木绑定与升级绿色预览");
        await WaitUi("""document.querySelector('#source').innerText.includes('new DynamicVar("Bonus", 3m)')&&document.querySelector('#source').innerText.includes('UpgradeValueBy(2m)')""","WebView2 变量 C# 实时更新");
        await Task.Delay(280);
        await Capture("layout-variables");
        await CheckUi("""
            document.querySelector('[data-act="removeVar:0"]').click();
            const removed=current().vars.length===0&&!current().desc.includes('{Bonus')&&!current().effects[1].var;
            p.items[0]=window.preVars;delete window.preVars;go('card',0);
            return removed;
            ""","变量移除与积木解绑");
        await CheckUi("""
            document.querySelector('[data-go="event"]').click();
            document.querySelector('[data-act="branch:0"]').click();
            const s=document.querySelector('#stage').innerText;
            return s.includes('75') && s.includes('铜锈');
            ""","事件分支与金币模拟");
        await CheckUi("""
            document.querySelector('[data-go="monster"]').click();
            document.querySelector('[data-act$="buff:power"]').click();
            const f=document.querySelector('#filter');f.value='力量';f.dispatchEvent(new Event('input',{bubbles:true}));
            const hit=document.querySelector('#picks').innerText.includes('StrengthPower');
            document.querySelector('#popup [data-act="close"]').click();
            return hit;
            ""","中文 Power 选择器");
        foreach(var page in new[]{"settings","relic","event","potion","character","monster","encounter","library","build","card"})
        {
            var result=await view.ExecuteScriptAsync($"document.querySelector('[data-go=\"{page}\"]').click(); document.body.dataset.page");
            Test(result=="\""+page+"\"","导航 "+page);
        }
        await Task.Delay(700);
        Test(await view.ExecuteScriptAsync("document.querySelector('#source').innerText.includes('OnPlay')")=="true","卡牌 C# 面板");
        async Task WaitUi(string expression,string label)
        {
            for(int retry=0;retry<200;retry++)
            {
                if(await view.ExecuteScriptAsync(expression)=="true"){Test(true,label);return;}
                await Task.Delay(100);
            }
            throw new InvalidDataException(label+" "+await view.ExecuteScriptAsync("document.querySelector('#assistant').innerText.slice(0,400)"));
        }
        await view.ExecuteScriptAsync("document.querySelector('#aiToggle').click()");
        await Task.Delay(300);
        await CheckUi("""
            const panel=document.querySelector('#assistant');
            return panel.dataset.expanded==='true' && Math.abs(panel.getBoundingClientRect().top-document.querySelector('#main').getBoundingClientRect().bottom)<1 &&
             document.querySelector('#aiTarget').textContent.includes('星芒斩') && document.querySelector('#aiConnection').classList.contains('ready');
            ""","Codex 底部停靠与编辑上下文");
        await CheckUi("""
            const effort=document.querySelector('#aiEffort');
            return effort.value==='low' && ['极速 (low)','均衡 (medium)','深度 (high)'].every((t,i)=>effort.options[i].textContent===t);
            ""","Codex 中文档位与极速默认");
        await Task.Delay(280);
        await using(var ui=File.Create(Cache("codex-panel.png")))
            await view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,ui);
        await CheckUi("""
            document.querySelector('[data-ai="idea:0"]').click();
            const input=document.querySelector('#aiPrompt');
            if(!input.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',shiftKey:true,bubbles:true,cancelable:true}))||workshopAI.running)return false;
            const effort=document.querySelector('#aiEffort');
            effort.value='max';effort.dispatchEvent(new Event('change',{bubbles:true}));
            return document.querySelector('#aiPrompt').value.includes('Bonus')&&effort.options.length===7&&effort.options[6].value==='none';
            ""","Codex 点击填入灵感与六档思考强度");
        await WaitUi("document.querySelector('#toast').textContent.includes('max')","Codex 顶栏档位保存");
        await CheckUi("""
            document.querySelector('#aiPrefs').click();
            return !document.querySelector('#aiSettings').hidden && document.querySelector('#cfg-effort').value==='max' &&
             document.querySelector('#cfg-path').value.toLowerCase().includes('codex.') && !document.querySelector('#cfg-autoDeploy').checked &&
             document.querySelector('#cfg-autoBuild').checked;
            ""","Codex 设置面板与部署默认关闭");
        await CheckUi("""
            const text=document.querySelector('#assistant').textContent+document.querySelector('#main').textContent;
            window.confirmCount=0;window.originalConfirm=window.confirm;
            window.confirm=()=>{window.confirmCount++;return false};
            return !/额度|审核|审阅|仅运行可信|需确认|请求部署|去图摘要/.test(text)&&text.includes('构建后自动部署到 mods/');
            ""","个人模式：精简欢迎、编辑和设置文案");
        await view.ExecuteScriptAsync("""
            document.querySelector('#cfg-autoDeploy').click();
            document.querySelector('#cfg-effort').value='low';
            document.querySelector('[data-ai="saveSettings"]').click();
            """);
        await WaitUi("document.querySelector('#aiSettings').hidden && document.querySelector('#aiEffort').value==='low' && document.querySelector('#assistant').dataset.ready==='true'","Codex 返回常用档位");
        await CheckUi("""
            document.querySelector('#aiPrefs').click();
            const ok=window.confirmCount===0 && document.querySelector('#cfg-autoDeploy').checked;
            document.querySelector('#cfg-autoDeploy').click();
            document.querySelector('[data-ai="saveSettings"]').click();
            return ok;
            ""","个人模式：主动开启自动部署无二次确认");
        await WaitUi("document.querySelector('#aiSettings').hidden&&document.querySelector('#assistant').dataset.ready==='true'","测试自动部署偏好已还原");
        await CheckUi("""
            const png=Uint8Array.from(atob(p.items[1].png),c=>c.charCodeAt(0));
            const transfer=new DataTransfer();
            transfer.items.add(new File([png],'smoke.png',{type:'image/png'}));
            document.querySelector('.dropPng').dispatchEvent(new DragEvent('drop',{dataTransfer:transfer,bubbles:true,cancelable:true}));
            return true;
            ""","Codex PNG 拖放事件");
        await WaitUi("p.items[0].png===p.items[1].png && dirty===true","Codex 拖放 PNG 解码与回填");
        await view.ExecuteScriptAsync("""
            (()=>{
                const copy=structuredClone(p);
                copy.id='AssistantUiCheck';
                Promise.all([api('save',{project:copy}),api('codex/clear',{id:copy.id})])
                  .then(([list])=>{ids=list;project(copy);go('card')});
            })();
            """);
        await WaitUi("p.id==='AssistantUiCheck' && document.querySelector('#aiTarget').textContent.includes('星芒斩')","Codex 测试工程切换");
        await view.ExecuteScriptAsync("document.querySelector('#aiPrompt').value='助手徽章测试';document.querySelector('#aiSend').click()");
        await WaitUi("""
            !window.workshopAI.running && p.items[0].cost===2 && !!document.querySelector('.aiItems button') &&
              !!document.querySelector('[data-ai^="undo:"]') && !!document.querySelector('.aiMessage .passed') &&
              !!document.querySelector('[data-ai="deploy"]')
            ""","Codex 发送、编译、工程回填、撤销与部署徽章");
        await view.ExecuteScriptAsync("document.querySelector('.aiItems button').click()");
        await WaitUi("!!document.querySelector('#artwork.alert') && page==='card'","Codex 徽章定位换图");
        await Task.Delay(400);
        await using(var output=File.Create(Cache("codex-result.png")))
            await view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,output);
        await view.ExecuteScriptAsync("document.querySelector('#aiPrompt').value='诊断展示测试';document.querySelector('#aiSend').click()");
        await WaitUi("""
            !window.workshopAI.running && !!document.querySelector('[data-ai^="retry:"]') &&
              !document.querySelector('.aiDetails').open && !document.querySelector('.failed p').textContent.includes('CS0') &&
              document.querySelector('.aiDetails pre').textContent.includes('cost')
            ""","Codex 技术诊断默认折叠并允许重试");
        await view.ExecuteScriptAsync("""document.querySelector('[data-ai^="retry:"]').click()""");
        await WaitUi("""
            !window.workshopAI.running && document.querySelector('#aiFeed').textContent.includes('已按均衡档重试') &&
             document.querySelector('#aiFeed').textContent.includes('均衡 (medium)') && document.querySelector('#aiEffort').value==='low'
            ""","Codex 临时升档重试不改常用档位");
        await view.ExecuteScriptAsync("""
            (()=>{
                const copy=structuredClone(template);
                copy.id='DockStudio';
                Promise.all([api('save',{project:copy}),api('codex/clear',{id:copy.id})])
                  .then(([list])=>{ids=list;project(copy);go('card')});
                document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape'}));
            })();
            """);
        await WaitUi("p.id==='DockStudio' && document.querySelector('#assistant').offsetHeight===180","Codex 独立场景工程与折叠状态");
        await Layout(false);
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        await CheckUi("const input=document.querySelector('#aiPrompt');input.value="+Encode(SnowRequest)+";"+"""
            input.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));
            return document.querySelector('#assistant').dataset.expanded==='true' && window.workshopAI.running &&
              !document.querySelector('#aiProgress').hidden && document.querySelector('#aiSend').innerText.includes('停止') &&
              !document.querySelector('#aiTimer').hidden;
            ""","Codex 底部 Enter 直接发送、自动展开、计时与停止入口");
        await WaitUi("""
            !window.workshopAI.running && current()?.zh==='雪殿之怒' && !!current().customPower &&
              document.querySelector('[data-bind$=".customPower.members"]').value.includes('BeforeSideTurnEnd') &&
              document.querySelector('.aiMessage:last-child .aiTiming').textContent.includes('极速 (low)') &&
              !!document.querySelector('.aiMessage:last-child .passed') && !dirty
            ""","Codex 雪殿之怒界面提交、附属能力、耗时与编译回填");
        Note($"雪殿之怒 WebView2 回车发送到显示通过：{elapsed.ElapsedMilliseconds} ms（离线 ICodexClient，含真实编译）");
        await CheckUi("""
            const row=document.querySelector('.aiMessage:last-child .aiActions');
            const badges=[...row.querySelectorAll('button,.aiTiming')].map(el=>el.getBoundingClientRect());
            const toast=document.querySelector('#toast').getBoundingClientRect();
            const rules=document.querySelector('.card .rules');
            if(rules.scrollHeight>rules.clientHeight+1)return [rules.scrollHeight,rules.clientHeight];
            return row.textContent.includes('雪殿之怒')&&row.textContent.includes('点击换图')&&row.textContent.includes('0 Error')&&
             badges.length>=5&&badges.every(r=>r.width>0&&Math.abs(r.y-badges[0].y)<10)&&toast.bottom<document.querySelector('#assistant').getBoundingClientRect().top;
            ""","Codex 雪殿之怒宽屏换图、编译、耗时、撤销和部署徽章与顶部提示");
        await WaitUi("!document.querySelector('#toast').classList.contains('visible')","Codex 提示正常消退");
        await Task.Delay(320);
        await Layout(true);
        await Capture("layout-expanded");
        await Capture("codex-snow");
        await view.ExecuteScriptAsync("document.querySelector('.aiMessage:last-child .aiItems button').click()");
        await WaitUi("""
            (()=>{
             const art=document.querySelector('#artwork.alert .dropPng');
             if(!art)return false;
             const frame=document.querySelector('#edit').getBoundingClientRect(),target=art.getBoundingClientRect();
             return current().zh==='雪殿之怒' && target.top>=frame.top && target.bottom<=frame.bottom;
            })()
            ""","Codex 换图徽章滚动定位并高亮插画区");
        foreach(var selector in new[]{"#top [data-act=deploy]",".aiMessage:last-child [data-ai=deploy]"})
        {
            await view.ExecuteScriptAsync($"document.querySelector('#toast').textContent='';document.querySelector('{selector}').click()");
            await WaitUi("window.confirmCount===0&&document.querySelector('#toast').textContent.includes('自检禁止部署')","个人模式：点击直达部署接口、自检拒绝写入 "+selector);
        }
        await CheckUi("""
            window.confirm=window.originalConfirm;
            document.dispatchEvent(new KeyboardEvent('keydown',{key:'k',ctrlKey:true,bubbles:true}));
            return document.activeElement.id==='aiPrompt' && window.workshopAI.errors===0;
            ""","Codex Ctrl+K 与零 JS 异常");
        await view.ExecuteScriptAsync("""
            (()=>{
              const copy=structuredClone(template);
              copy.id='BatchStudio';
              document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape'}));
              Promise.all([api('save',{project:copy}),api('codex/clear',{id:copy.id})]).then(([list])=>{ids=list;project(copy)});
            })();
            """);
        await WaitUi("p.id==='BatchStudio' && document.querySelector('#assistant').offsetHeight===180 && page==='overview'","批量界面独立工程");
        await CheckUi("""
            const q=s=>document.querySelector(s);
            q('[data-act=batchAll]').click();
            if(q('#aiScope').value!=='selected'||chosen().length!==p.items.length)return '全选';
            q('[data-act=batchClear]').click();
            if(chosen().length)return '清空';
            q('[data-column=event]').click();
            q('[data-act="openEntry:2"]').click();
            if(!q('.editTabs [data-pick]').checked || !q('.logic'))return '分类页同步';
            q('.editTabs [data-pick]').click();
            q('[data-act="go:overview"]').click();
            q('#aiScope').value='all';q('#aiScope').dispatchEvent(new Event('change'));
            if(q('#aiTarget').textContent!=='全工程自由判断'||chosen().length)return '全工程';
            q('.pillar[data-kind=card] [data-pick]').click();
            q('.pillar[data-kind=relic] [data-pick]').click();
            if(q('#aiAutonomy').getAttribute('aria-pressed')!=='true')return '自主判断未开启';
            q('#aiAutonomy').click();
            return q('#aiTarget').textContent==='批量已选 · 2 项' && q('#aiScope').title.includes('星芒斩') && q('#aiScope').title.includes('风铃') && q('#pickedCount').textContent==='已勾选 2 项';
            ""","五栏全选、清空、分类多选与底部批量范围芯片");
        await WaitUi("document.querySelector('#aiAutonomy').textContent==='允许本地快模'","允许本地快模开关");
        await view.ExecuteScriptAsync("document.querySelector('#aiAutonomy').click()");
        await WaitUi("document.querySelector('#aiAutonomy').textContent==='GPT 自主判断'","恢复 GPT 自主判断");
        await CheckUi("""
            const q=s=>document.querySelector(s),draft=q('#aiPrompt');
            draft.value='请给勾选的卡牌和遗物批量设计前后置逻辑，由你自由判断平衡。\n星芒斩：有易伤目标时发金光并增伤；斩杀后回 1 费、抽 1 张。\n雾海风铃：在缺少格挡时提供保护，低血量时额外回复。';
            draft.dispatchEvent(new Event('input',{bubbles:true}));draft.focus();
            return q('#aiScope').value==='selected'&&draft.clientHeight>=108&&q('.aiTop').scrollWidth<=q('.aiTop').clientWidth+1;
            ""","批量需求框 ≥108px 与 GPT 范围");
        await WaitUi("!document.querySelector('#toast').classList.contains('visible')","批量选择提示消退");
        await Task.Delay(350);
        await Capture("layout-batch-select");
        await view.ExecuteScriptAsync("document.querySelector('#aiSend').click()");
        await WaitUi("""
           !window.workshopAI.running && !!document.querySelector('.batchResults') && document.querySelectorAll('.batchCard').length===2 &&
           document.querySelector('.aiMessage:last-child .passed').textContent.includes('0 Error') &&
           document.querySelector('.aiMessage:last-child').textContent.includes('撤销整批改动') && document.querySelector('#assistant').dataset.expanded==='true'
           ""","批量提交、编译徽章与整批撤销入口");
        await Viewport(1920,1080);
        await view.ExecuteScriptAsync("document.querySelector('.batchCard [data-ai^=\"jump:\"]').click()");
        await WaitUi("""
            page==='card' && current().id==='Beacon' && document.querySelector('.logic[open] [data-bind$=".preConditionMode"]').value==='glow' &&
            document.querySelector('.logic [data-bind$=".postCode"]').value.includes('WasTargetKilled') &&
            document.querySelector('.preview').dataset.view==='code' && document.querySelector('#source').textContent.includes('ShouldGlowGoldInternal')
            ""","批量结果定位前后置逻辑与源码");
        await CheckUi("""
            const field=document.querySelector('.logic [data-bind$=".preCode"]');
            field.value=field.value.replace('bool exposed','var exposed');field.dispatchEvent(new Event('input',{bubbles:true}));
            return field.value.startsWith('var exposed');
            ""","编辑前置代码");
        await WaitUi("document.querySelector('#source').textContent.includes('var exposed')","前置编辑实时更新源码");
        await view.ExecuteScriptAsync("""
            (()=>{
             const field=document.querySelector('.logic [data-bind$=".preCode"]');
             field.value=field.value.replace('var exposed','bool exposed');field.dispatchEvent(new Event('input',{bubbles:true}));
             document.querySelector('.logic').scrollIntoView({block:'start'});
            })()
            """);
        await WaitUi("document.querySelector('#source').textContent.includes('bool exposed') && !document.querySelector('#toast').classList.contains('visible')","恢复编译版本源码");
        await Task.Delay(400);
        await CheckUi("""
            const nodes=[...document.querySelectorAll('html,body,#main,.logic,.aiTop,.batchResults,.aiActions,.aiCompose')];
            return nodes.every(n=>n.scrollWidth<=n.clientWidth+1)&&document.querySelector('#aiPrompt').clientHeight>=108&&
              !!document.querySelector('.editTabs [data-pick]:checked') && !window.workshopAI.errors;
            ""","批量与前后置界面无溢出、零 JS 异常");
        await Capture("layout-prepost-editor");
        await view.ExecuteScriptAsync("document.querySelector('.batchArt').click()");
        await WaitUi("!!document.querySelector('#artwork.alert') && !window.workshopAI.errors","批量换图直达");
        await CheckUi("""
            document.querySelector('#aiClearBatch').click();
            return document.querySelector('#aiScope').value==='active'&&!chosen().length&&!window.workshopAI.errors;
            ""","批量芯片一键清空");
        await Viewport(1440,900);
        await CheckUi("""
            document.querySelector('[data-go="overview"]').click();
            document.querySelector('#aiPrefs').click();
            const q=s=>document.querySelector(s);
            if(q('#aiSettings').hidden||q('#aiProfile').value!=='local'||q('#aiProfile').options.length!==2)return false;
            q('[data-provider=new]').click();
            if(document.querySelectorAll('.preset').length!==13)return false;
            q('[data-provider="preset:deepseek"]').click();
            return q('#cfg-base').value==='https://api.deepseek.com/v1'&&q('#cfg-model').value==='deepseek-chat'&&
             q('#cfg-key').type==='password'&&q('#cfg-key').value===''&&q('#cfg-effort').value==='none';
            ""","网关 UI 方案管理与 13 项接入预设");
        await view.ExecuteScriptAsync("document.querySelector('#cfg-base').value="+Encode(mockUrl+"/v1")+";"+"""
            document.querySelector('#cfg-name').value='本地回环测试';
            document.querySelector('[data-provider=models]').click();
            """);
        await WaitUi("document.querySelector('#cfg-models').options.length===3","网关 UI 拉取模型");
        await CheckUi("""
            const list=document.querySelector('#cfg-models');
            list.value='jade-mini';list.dispatchEvent(new Event('change'));
            document.querySelector('[data-provider=probe]').click();
            return document.querySelector('#cfg-model').value==='jade-mini';
            ""","网关 UI 选择模型");
        const string probeOk="document.querySelector('#cfgResult').dataset.state==='ok'&&document.querySelector('#cfgResult').textContent.includes(' ms')";
        await WaitUi(probeOk,"网关 UI 连接测试与延迟");
        await view.ExecuteScriptAsync("document.querySelector('[data-ai=saveSettings]').click()");
        const string ready="!document.querySelector('#aiProfile').disabled && document.querySelector('#aiSettings').hidden && document.querySelector('#assistant').dataset.ready==='true' && document.querySelector('#aiConnection').classList.contains('ready')";
        await WaitUi(ready+"&&document.querySelector('#aiProfile').selectedIndex===2","网关 UI 保存并启用");
        async Task SelectProfile(int index,string name)
        {
            await view.ExecuteScriptAsync($"document.querySelector('#aiProfile').selectedIndex={index};document.querySelector('#aiProfile').dispatchEvent(new Event('change'))");
            await WaitUi(ready+"&&document.querySelector('#aiProfile').selectedIndex==="+index+"&&document.querySelector('#aiProfile').selectedOptions[0].textContent.includes("+Encode(name)+")",
                "网关 UI 切换至 "+name);
            Test(AiSettings.Load(OfflineCodex.Folder).Current.Name==name,"网关 UI 持久化 "+name);
        }
        await SelectProfile(0,"本机 Codex CLI");
        await SelectProfile(1,"星桥测试");
        await SelectProfile(2,"本地回环测试");
        await SelectProfile(1,"星桥测试");
        await CheckUi("""
            document.querySelector('#aiPrefs').click();
            const q=s=>document.querySelector(s);
            q('[data-provider=copy]').click();
            if(q('#cfg-key').value||q('#cfg-key').placeholder.includes('3456'))return false;
            q('.profileRow.active').click();
            q('[data-provider=models]').click();
            return q('#cfg-key').value===''&&q('#cfg-key').placeholder.includes('sk-****3456')&&q('#cfg-headers').value===''&&
             !q('#aiSettings').innerHTML.includes('sk-test-secret-123456');
            ""","网关 UI 仅掩码、复制不携带密钥");
        await WaitUi("document.querySelector('#cfg-models').options.length===3","网关 UI 已存配置拉取模型");
        await view.ExecuteScriptAsync("document.querySelector('[data-provider=probe]').click()");
        await WaitUi(probeOk+"&&!document.querySelector('#toast').classList.contains('visible')","网关 UI 已存配置连接成功");
        await Task.Delay(350);
        await CheckUi("""
            const nodes=[...document.querySelectorAll('html,body,.aiTop,#aiSettings,.providerSide,.providerBody,#profileFields,.cfgGrid,.sharedPrefs,.profileFoot')];
            return nodes.every(n=>n.scrollWidth<=n.clientWidth+1)&&!window.workshopAI.errors&&document.querySelector('.profileRow.selected.active')!==null;
            ""","网关 UI 双栏配置无溢出、零 JS 异常");
        await Capture("layout-api-providers");
        await view.ExecuteScriptAsync("document.querySelector('[data-ai=dismiss]').click()");
        await SelectProfile(0,"本机 Codex CLI");
        await Task.Delay(280);
        await CheckUi("return document.querySelector('#aiPrompt').clientHeight>=108&&!window.workshopAI.errors;",
            "网关 UI 返回大需求框");
        await TaskUi(view,WaitUi,CheckUi,Capture);
    }
}
