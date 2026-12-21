using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using static Maker.Core.Workspace;

namespace Maker.Core;

sealed partial class GameDecompiler
{
    internal static GameDecompiler ForUiCheck(string dir)
    {
        var game=ForCheck();
        game.Archive=PckArchive.Pack(Path.Combine(dir,"empty.pck"),[]);
        foreach(var (name,choices) in new Dictionary<string,string[]>{
            ["CardType"]=["Attack","Skill","Power"],["CardRarity"]=["Common","Uncommon","Rare"],
            ["RelicRarity"]=["Ancient","Common"],["CardKeyword"]=["Exhaust","Retain"],["TargetType"]=["AnyEnemy","Self"]})
            game.Models.Add(new("enum",name,name,name,"","","",choices));
        game.Models.Add(new("relicPool","SharedRelicPool","SharedRelicPool","共享遗物","","","",[]));
        game.Models.Add(new("cardPool","IroncladCardPool","IroncladCardPool","铁甲战士","","","",[]));
        game.Models.Add(new("card","SampleCard","SampleCard","星轨","","","",[]));
        game.Models.Add(new("power","SamplePower","SamplePower","星光","","","",[]));
        return game;
    }
}

static partial class Smoke
{
    // Optional real DOM check: no Steam discovery, no installed assets, no account or provider.
    internal static int OfflineUi()
    {
        string dir=Directory.CreateDirectory(Cache("checks","ui-"+Guid.NewGuid().ToString("N"))).FullName;
        using var log=new StreamWriter(Cache("workshop-ui-check.txt")){AutoFlush=true};
        int result=1;
        ApplicationConfiguration.Initialize();
        Application.ThreadException+=(_,e)=>{log.WriteLine("FAIL "+e.Exception);Application.Exit();};
        using var host=new Form{ShowInTaskbar=false,Opacity=0,ClientSize=new Size(1440,900)};
        host.Shown+=async (_,_)=>{
            try
            {
                InitWebView();
                var game=GameDecompiler.ForUiCheck(dir);
                var store=new ProjectStore(Path.Combine(dir,"projects"));
                var settings=new AiSettings{ActiveProfileId="local",Profiles=[AiProfile.Default(new(){ReasoningEffort="xhigh"})],AutoBuild=false,PreferGpt=true};
                var builder=new ModBuilder(game,new ChildRunner(CancellationToken.None),dir);
                var answer=new StudioAnswer("已设计",[new("relic","Ancient1_Test","zh",Encode("新星"))]){
                    IconJobs=[new("relic","Ancient1_Test","云环")]
                };
                var client=new WorkspaceTests.Client{Answer=new(Encode(answer),null),HoldDeep=true};
                var installs=new List<Project>();
                Task<QuickReplaceResult> Simulate(Project candidate,bool closeGame,bool launchGame,CancellationToken token)
                {
                    token.ThrowIfCancellationRequested();
                    if(closeGame||launchGame)throw new InvalidOperationException("自动替换不能关闭或启动游戏");
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    var generated=new ModCodeGenerator(game,candidate).Generate(true);
                    if(!generated.Sources.ContainsKey("AncientVisuals.cs"))throw new InvalidDataException("场景未打包");
                    installs.Add(candidate);
                    var build=new BuildResult(candidate.Id,"隔离生成，未安装",[],dir,dir,timer.ElapsedMilliseconds,[]);
                    return Task.FromResult(new QuickReplaceResult(false,"隔离测试替换",build.Milliseconds,false,build));
                }
                var assistant=new CodexAssistant(store,game,builder,dir,settings,client,CancellationToken.None,null,Simulate);
                using var api=new LocalApiServer(game,store,builder,assistant,null);
                api.Start();
                var options=new CoreWebView2EnvironmentOptions(MainForm.BrowserArguments()+" --disable-background-timer-throttling");
                log.WriteLine("WebView2: creating environment "+options.AdditionalBrowserArguments);
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(dir,"webview"),options).WaitAsync(TimeSpan.FromSeconds(20));
                using var view=new WebView2{Dock=DockStyle.Fill};
                host.Controls.Add(view);
                log.WriteLine("WebView2: creating controller");
                await view.EnsureCoreWebView2Async(env).WaitAsync(TimeSpan.FromSeconds(25));
                log.WriteLine("WebView2: registering local scripts");
                var core=view.CoreWebView2;
                core.NavigationStarting+=(_,e)=>e.Cancel=!e.Uri.StartsWith(api.Origin+"/",StringComparison.Ordinal);
                core.Settings.AreDefaultScriptDialogsEnabled=false;
                core.Settings.AreDevToolsEnabled=false;
                await core.AddScriptToExecuteOnDocumentCreatedAsync("""
                    // Record only transport shape, never PNG bytes or request text.
                    const fetchLocal=window.fetch.bind(window);
                    window.taskTransport=[];
                    window.fetch=(url,options)=>{
                      const endpoint=String(url).split('/api/codex/tasks/')[1];
                      if(endpoint==='result'&&window.mergeProbe)mergeProbe.reads++;
                      if(endpoint==='send'&&window.failNextSend){
                       window.failNextSend=false;
                       return Promise.resolve(new Response('{"error":"模拟请求未受理"}',{status:400}))
                      }
                      if(endpoint==='state'&&window.dropNextStatus){
                       window.dropNextStatus=false;
                       return Promise.reject(new TypeError('Failed to fetch'))
                      }
                      if(['send','retry','retryFast','apply','undo','preapply','preundo'].includes(endpoint)){
                       const request=JSON.parse(options.body);
                       taskTransport.push({endpoint,project:'project'in request,revision:/^[a-fA-F0-9]{64}$/.test(request.revision),
                         mode:request.mode,selected:request.selected?.length,images:request.images?.length,strict:request.strictSelection});
                      }
                      return fetchLocal(url,options)
                    };
                    window.uiErrors=[];
                    window.addEventListener('error',e=>uiErrors.push(e.error?.stack||e.message));
                    window.addEventListener('unhandledrejection',e=>uiErrors.push(e.reason?.stack||String(e.reason)));
                    window.confirm=()=>{throw Error('unexpected confirmation')};
                    """);
                log.WriteLine("WebView2 "+env.BrowserVersionString+" / "+api.Transport);
                core.Navigate(api.Origin+"/");
                async Task Wait(string expr,string label)
                {
                    for(int i=0;i<100;i++)
                    {
                        if(await view.ExecuteScriptAsync(expr)=="true"){log.WriteLine("PASS "+label);return;}
                        await Task.Delay(70);
                    }
                    throw new InvalidDataException(label+" "+await view.ExecuteScriptAsync("[window.uiErrors,document.body.innerText.slice(-350)]"));
                }
                async Task Check(string script,string label)
                {
                    var answer=await view.ExecuteScriptAsync("(()=>{try{"+script+"}catch(e){return e.stack}})()");
                    if(answer!="true")throw new InvalidDataException(label+" "+answer);
                    log.WriteLine("PASS "+label);
                }
                await Wait("document.body?.dataset.ready==='ok'","离线工作台初始化");
                await view.ExecuteScriptAsync("$('#ancientOpen').click()");
                await Wait("$('#ancientHall')?.dataset.ready==='true'","离线先古殿堂已就绪");
                async Task CapturePreflight(string name)
                {
                    await Task.Delay(180);
                    string path=Cache(name+".png");
                    await using(var file=File.Create(path))
                        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
                    PckArchive.CheckPng(File.ReadAllBytes(path));
                    log.WriteLine("PASS WebView2 预检截图 "+path);
                }
                await Check("""
                    const panel=document.createElement('div');
                    panel.id='testMotion';document.body.append(panel);
                    const test=window.designSample={};
                    sceneMotion.mount(panel,test,(field,v)=>test[field]=v);
                    panel.querySelector('#mvCount').value=11;
                    panel.querySelector('[data-mv="compose"]').click();
                    return true
                    ""","先古动画面板 · 请求生成");
                await Wait("window.designSample.portraitMotion?.frames.length===11","先古动画面板 · 本机接口返回 11 帧");
                await Check("""
                    const panel=document.querySelector('#testMotion');
                    panel.querySelector('[data-mv="undo"]').click();
                    panel.remove();
                    const pass=!window.designSample.portraitMotion?.frames.length;
                    delete window.designSample;return pass
                    ""","先古动画面板 · 撤销不保留新帧");
                await Check($$"""
                    window.prePhoto=JSON.stringify(p);
                    const paste=new DataTransfer();
                    paste.items.add(imageDesk.asFile('{{Artwork.Relic}}'));
                    const ev=new ClipboardEvent('paste',{bubbles:true,cancelable:true,clipboardData:paste});
                    $('#taskPrompt').dispatchEvent(ev);
                    return ev.defaultPrevented && !$('#imageDesk').open
                    ""","模拟 Ctrl+V 直接附图，不打开图库、不改工程");
                await Wait("!!$('#taskAttachments img')?.naturalWidth","聊天栏 · PNG 缩略图解码");
                await Check($$"""
                    $('#taskAttachments [data-unattach]').click();
                    imageDesk.open('assistant',imageDesk.asFile('{{Artwork.Relic}}'));
                    return $('#imageDesk').open&&$('#imDest').value==='-1'
                    ""","图库 · 同一工作栏可选图库来源");
                await Wait("!!$('#imageDesk .imStage img')?.naturalWidth","图库 · PNG 已解码");
                await Check("""
                    $('#imGame').click();
                    if($('#imType').hidden||$('#imAnalyze').disabled)return false;
                    $('#imProject').click();
                    $('#imAnalyze').click();return true
                    ""","图库 · 切换游戏与工程来源，附单张预览");
                await Wait("!$('#imageDesk').open && !!$('#taskAttachments img')?.naturalWidth","图库 · 预览仅附在本栏");
                await Check("""
                    $('#taskAttachments [data-unattach]').click();
                    if(JSON.stringify(p)!==window.prePhoto||$('#taskAttachments img'))return false;
                    delete window.prePhoto;
                    const f=document.createElement('div');
                    f.id='stage';f.style='position:fixed;left:-900px;top:0;width:320px;height:400px';
                    f.innerHTML='<div class="card" style="zoom:1"><div class="cost">3</div><div class="title">超长卡名文字防碰撞</div><div class="portrait"></div><div class="type">能力</div><div class="rules"></div><div class="keys">固有</div></div>';
                    f.querySelector('.rules').textContent='回合开始，获得一层力量。'.repeat(25);
                    $('#main').append(f);window.fitFixture=f;return true
                    ""","图库 · 移除待发预览，工程未变化");
                await Wait("""
                    (()=>{
                      const title=fitFixture.querySelector('.title'),body=fitFixture.querySelector('.rules');
                      const range=document.createRange();range.selectNodeContents(title);
                      return parseFloat(getComputedStyle(title).fontSize)<19 && title.clientWidth>=title.scrollWidth-1 &&
                       range.getBoundingClientRect().left>fitFixture.querySelector('.cost').getBoundingClientRect().right &&
                       body.clientHeight>0 && body.scrollHeight>body.clientHeight && body.tabIndex===0 &&
                       body.getBoundingClientRect().bottom<=fitFixture.querySelector('.keys').getBoundingClientRect().top+1
                    })()
                    ""","排版 · 卡名避开费用、长文可滚动且不压关键词");
                await view.ExecuteScriptAsync("fitFixture.remove();delete window.fitFixture");
                await MarqueeUi(view,Wait,Check);
                await view.ExecuteScriptAsync("$('#multiCodex').click()");
                await Wait("""
                    document.activeElement===$('#taskPrompt') && $('#taskContext').innerText.includes('已选 1 项') &&
                    $('#assistant').dataset.expanded==='true'
                    ""","多选直接交给 AI，聚焦统一输入框");
                await Check("""
                    if(document.querySelectorAll('#aiToggle').length!==1 || $('#aiPrompt') || $('#aiSend') ||
                      $('#taskLanes') || $('#taskMode') || !$('#taskMenu').hidden || !$('#taskList').hidden)return false;
                    $('#aiToggle').click();
                    return $('#assistant').dataset.expanded==='false' || $('#assistant').classList.contains('mini')
                    ""","单入口折叠，无旧助手、固定槽位或模式下拉");
                await view.ExecuteScriptAsync("document.dispatchEvent(new KeyboardEvent('keydown',{key:'k',ctrlKey:true,bubbles:true,cancelable:true}))");
                await Wait("document.activeElement===$('#taskPrompt')&&$('#assistant').dataset.expanded==='true'","Ctrl+K 重新展开并聚焦");

                await Check("""
                    const input=$('#taskPrompt');
                    const enter=new KeyboardEvent('keydown',{key:'Enter',shiftKey:true,bubbles:true,cancelable:true});
                    input.dispatchEvent(enter);
                    if(enter.defaultPrevented)return false;
                    $('#taskContext').click();
                    $('#composerFull').click();
                    const full=$('#assistant').classList.contains('composerWriting');
                    $('#composerFull').click();
                    return full && !chosen().length && $('#taskContext').innerText==='全工程'
                    ""","Shift+Enter 保留换行，解除勾选范围并放大、还原");
                await view.ExecuteScriptAsync("$('#taskModel').click()");
                await Wait("!$('#aiSettings').hidden&&$('#cfg-effort')?.value==='xhigh'&&!!$('#savedProfiles .profileRow')",
                    "统一模型按钮打开接口与思考档位设置");
                await view.ExecuteScriptAsync("$('[data-ai=dismiss]').click()");
                await Wait("$('#aiSettings').hidden&&document.activeElement===$('#taskPrompt')","返回同一输入框");

                var project=WorkspaceTests.Sample();
                project.Name="暮光航标";
                project.Items[0].Desc="每场战斗的第三回合，获得 5 点格挡。";
                project.AncientScenes[0].Name="观星者";
                await view.ExecuteScriptAsync($"project({Encode(project)},false);save(true)");
                await Wait("!dirty&&!!live.revision&&!$('#taskSend').disabled&&$('#taskContext').innerText.includes('全工程')",
                    "模拟 NewMod 工程已保存，切换工程不继承选中范围");
                await Check("""
                    window.oldHash=live.revision;window.oldPng=p.items[0].png;
                    window.composeTest=(text,enter=false)=>{
                      const el=$('#taskPrompt');
                      el.value=text;el.dispatchEvent(new Event('input',{bubbles:true}));
                      if(enter)el.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));
                      else $('#taskSend').click()
                    };
                    if($('#taskTools').checked||$('#taskStrict').checked||$('input[name=taskMode][value=chat]')||
                       !$('#taskAuthority').innerText.includes('全权工作模式')||!$('input[name=taskMode][value=direct]').checked)return false;
                    composeTest('按方案完善云环',true);return true
                    ""","全权工作模式默认轻量工具策略，Enter 一键发送");
                await Wait("""
                    $('#taskFastRetry').offsetWidth>0 &&
                    $('#taskPhase').innerText.includes('正在核对费用') && $('#taskPhase').innerText.includes('234 B') &&
                    /已用 [1-9]\d*s .*xhigh/.test($('#taskElapsed').innerText)
                    ""","助手实时显示秒数、档位和步骤进度");
                await Check("""
                    for(const key of ['#taskBar','#taskProgress']){
                      const el=$(key);if(el.scrollWidth>el.clientWidth+1)return [key,el.scrollWidth,el.clientWidth]
                    }
                    return true
                    ""","助手工具栏及进度栏无横向溢出");
                if(client.Editable)throw new InvalidDataException("常规编辑不应复制工具工作区");
                await view.ExecuteScriptAsync("$('#taskFastRetry').click()");
                await Wait("""
                    p.items[0]?.zh==='新星' && p.items[0].png!==oldPng && live.revision!==oldHash &&
                    !!$('#taskFlow [data-undo]') && $('.overviewItem').innerText.includes('新星') && !taskDesk.committing
                    ""","模型补丁与 iconJobs 无确认回写并热刷新总览");
                if(client.Effort!="low" || client.Editable || client.Cancelled!=1 || client.Images!=1)
                    throw new InvalidDataException("极速重试档位或任务串线");
                log.WriteLine("PASS 一键停止后以 low 重试，图像只生成一次");
                await view.ExecuteScriptAsync("$('#taskFlow [data-undo]').click()");
                await Wait("p.items[0].zh==='云环'&&p.items[0].png===oldPng&&live.revision===oldHash&&!taskDesk.committing",
                    "一键撤销模型改动恢复图片和工程哈希");

                client.HoldDeep=false;
                await Check("""
                    if($('#taskTools').checked)return false;
                    $('#taskMore').click();$('#taskTools').click();
                    return $('#taskTools').checked&&$('#taskMenu').hidden
                    ""","极速重试不改变偏好，更多菜单可手动启用本地工具");
                await view.ExecuteScriptAsync("window.transportStart=taskTransport.length; window.dropNextStatus=true");
                foreach(string mark in new[]{"甲","乙"})
                {
                    client.Answer=new(Encode(new StudioAnswer("校对完成"+mark,[])),null);
                    await view.ExecuteScriptAsync($"composeTest('执行工程校对{mark}')");
                    await Wait($"$('#taskFlow').innerText.includes('校对完成{mark}')&&$('#taskTools').checked&&!$('#taskSend').disabled",
                        "手动工具偏好跨轮保留 "+mark);
                    if(!client.Editable || client.Effort!="xhigh")throw new InvalidDataException("启用本地工具或档位偏好失效");
                }
                await Check("return !window.dropNextStatus&&taskTransport.slice(transportStart).filter(t=>t.endpoint==='send').length===2",
                    "任务状态连接中断后恢复轮询，不重复发送请求");
                await view.ExecuteScriptAsync("$('#taskMore').click();$('#taskTools').click();$('#taskNew').click();go('home')");
                await Wait("!$('#taskTools').checked&&!$('#taskFlow article[data-state]')&&!$('#taskSend').disabled","新对话进入空白态");
                client.Answer=new(Encode(new StudioAnswer("云环在第三回合提供 5 点格挡，适合需要时间铺垫的卡组。",[])),null);
                await view.ExecuteScriptAsync("composeTest('云环适合什么卡组？')");
                await Wait("!!$('#taskFlow article[data-state=answered]')&&live.revision===oldHash&&!$('#taskSend').disabled",
                    "全权模式下模型对纯咨询返回空编辑，只答复不改工程");
                if(client.Editable)throw new InvalidDataException("讨论误开工作区编辑");

                var imageGate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                client.ImageGate=imageGate;
                async Task Draw()
                {
                    await view.ExecuteScriptAsync("composeTest('给云环画个图标')");
                    await Wait("""
                        $('#taskPhase').innerText.includes('1/1') && $('#taskPhase').innerText.includes('云环') &&
                        !$('#taskSend').disabled && $('#taskSend').innerText.includes('停止')
                        ""","自然语言直达生图，显示当前条目、进度与停止按钮");
                }
                await Draw();
                await view.ExecuteScriptAsync("$('#taskSend').click()");
                await Wait("!!$('#taskFlow article[data-state=stopped]')&&live.revision===oldHash&&p.items[0].png===oldPng",
                    "停止生图不覆盖原图");
                await view.ExecuteScriptAsync("$('#taskFlow article[data-state=stopped] [data-turn-delete]').click()");
                await Wait("document.querySelectorAll('#taskFlow article[data-state]').length===1&&!!$('#taskFlow article[data-state=answered]')",
                    "删除已停止的轮次，保留同会话历史");
                await Draw();
                imageGate.SetResult();
                await Wait("""
                    p.items[0].png!==oldPng && live.revision!==oldHash && !taskDesk.committing &&
                    !!$('#taskFlow [data-undo]') && $('#taskFlow [data-icons] img')?.naturalWidth>0 &&
                    !!$('#taskFlow [data-jump]') && $('#taskFlow details')?.open===false
                    ""","无确认生图替换完成，显示缩略图与撤销");
                await Wait("!$('#toast').classList.contains('visible')","轻提示自动退场");
                await view.ExecuteScriptAsync("$('#taskFlow article[data-state=answered] [data-turn-delete]').click()");
                await Wait("document.querySelectorAll('#taskFlow article[data-state]').length===1&&!!$('#taskFlow [data-undo]')",
                    "单条 × 无确认删除，不影响其他修改");
                await Wait("$('#taskFlow [data-icons] img')?.naturalWidth>0","删除同会话其他轮次后仍可查看图片");
                await Task.Delay(200);
                string screenshot=Cache("layout-simple-ai.png");
                await using(var image=File.Create(screenshot))
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,image);
                PckArchive.CheckPng(File.ReadAllBytes(screenshot));
                log.WriteLine("PASS WebView2 实机截图 "+screenshot);
                await view.ExecuteScriptAsync("$('#taskHistory').click()");
                await Wait("!$('#taskList').hidden&&document.querySelectorAll('#taskList [data-delete]').length===2",
                    "紧凑历史菜单保留两个对话");
                await view.ExecuteScriptAsync("$('#taskList [data-thread][aria-pressed=false]').click()");
                await Wait("$('#taskFlow').innerText.includes('校对完成乙')&&!$('#taskSend').disabled","历史菜单切换对话");
                await view.ExecuteScriptAsync("""
                    $('#taskHistory').click();
                    $('#taskList [data-thread][aria-pressed=false]').parentElement.querySelector('[data-delete]').click()
                    """);
                await Wait("document.querySelectorAll('#taskList [data-delete]').length===1&&$('#taskFlow').innerText.includes('校对完成乙')",
                    "历史 × 无确认删除非当前会话，保留当前对话");
                await view.ExecuteScriptAsync("""
                    $('#taskPrompt').value='未发送草稿';$('#taskPrompt').dispatchEvent(new Event('input',{bubbles:true}));
                    $('#taskClear').click()
                    """);
                await Wait("""
                    !!$('#taskFlow .aiWelcome') && !$('#taskList [data-thread]') && !taskDesk.hasDraft &&
                    p.items[0].png!==oldPng && !$('#taskSend').disabled
                    ""","一键清空对话与草稿，不撤销已应用的图片");
                client.Answer=new("invalid-json",null);
                await view.ExecuteScriptAsync("composeTest('检查遗物相互作用')");
                await Wait("!!$('#taskFlow [data-retry]') && !!$('#taskFlow [data-fast]') && !$('#taskSend').disabled",
                    "错误消息保留原文并提供两种重试");
                client.Answer=new(Encode(new StudioAnswer("已完成重试",[])),null);
                await view.ExecuteScriptAsync("$('#taskFlow [data-retry]').click()");
                await Wait("$('#taskFlow').innerText.includes('已完成重试')&&!$('#taskSend').disabled","原档位重试完成");
                if(client.Editable || client.Effort!="xhigh")throw new InvalidDataException("原档重试配置错误");
                client.Answer=new(Encode(new StudioAnswer("待预览",[new("relic","Ancient1_Test","zh",Encode("光轮"))])),null);
                await view.ExecuteScriptAsync("""
                    $('#taskMore').click();$('input[name=taskMode][value=review]').click();composeTest('核对并调整遗物名称')
                    """);
                await Wait("!!$('#taskFlow [data-apply]')&&p.items[0].zh==='云环'&&!taskDesk.committing",
                    "可选先预览模式不直接改动工程");
                await view.ExecuteScriptAsync("$('#taskFlow [data-discard]').click()");
                await Wait("!!$('#taskFlow [data-state=discarded]') && p.items[0].zh==='云环'","放弃预览不改工程");
                client.HoldDeep=true;
                await view.ExecuteScriptAsync("""
                    $('#taskMore').click();$('input[name=taskMode][value=direct]').click();composeTest('请仔细核实原版类签名')
                    """);
                await Wait("!$('#taskProgress').hidden&&$('#taskPhase').innerText.includes('234 B')&&!$('#taskClear').disabled",
                    "清空后可继续发起工作区任务");
                int cancellations=client.Cancelled;
                await view.ExecuteScriptAsync("$('#taskClear').click()");
                await Wait("!!$('#taskFlow .aiWelcome')&&!$('#taskList [data-thread]')&&$('#taskProgress').hidden&&!$('#taskSend').disabled",
                    "清空运行中对话后自动返回欢迎态");
                if(client.Cancelled!=cancellations+1 || assistant.RunningJobs)throw new InvalidDataException("任务未停止");
                string home=Path.Combine(dir,"studio_tasks",project.Id);
                if(Directory.Exists(home) && Directory.EnumerateFileSystemEntries(home).Any())
                    throw new InvalidDataException("清空后仍残留会话文件");
                log.WriteLine("PASS 清空后会话文件及快照无残留");
                await AutoFitUi(host,view,log,Wait,Check);
                await view.ExecuteScriptAsync("ancientHall.openAct(3);go('ancients')");
                await Wait("$('#ancientStudio')?.dataset.act==='3' && !$('#sceneTools').hidden","先古排版 · 打开第三章");
                await Check("""
                    window.longCue='本机正文：夜色渐深，山风吹过远处的灯火。这是我们为明日准备的礼物，愿你一路顺风。'.repeat(10);
                    const input=$('#sceneDialogue');input.value=longCue;input.dispatchEvent(new Event('input'));
                    $('#sceneBoxOpening').click();
                    $('#sceneDialogueBox').nextElementSibling.click();
                    const t=[...document.querySelectorAll('#imageDesk [data-imrow]')].find(b=>b.innerText.includes('第3章 · 立绘'));
                    if(!t)return $('#imageDesk .imGrid').innerText;
                    t.click();
                    if(!$('#imApply').textContent.includes('对话框'))return $('#imApply').textContent;
                    $('#imApply').click();return true
                    ""","图库 · 第三章立绘复用为对话框");
                await Wait("!$('#imageDesk').open&&p.ancientScenes[0].dialogueBox===p.ancientScenes[0].portrait&&$('#scenePreviewLine').textContent===longCue",
                    "图库 · 本地复用生效且未改写台词");
                await Task.Delay(400);
                log.WriteLine("Typography "+await view.ExecuteScriptAsync("""
                    ['#scenePreview','.as-banner','.as-bubble','.as-balloon','#scenePreviewLine','.imFull','.imFull div'].map(sel=>{
                       const el=$(sel),r=el.getBoundingClientRect();
                       return [sel,el.hidden,el.textContent.length,r.top,r.bottom,el.clientWidth,el.clientHeight,el.scrollHeight,getComputedStyle(el).fontSize]
                    })
                    """));
                await Wait("""
                    !$('.imFull').hidden && $('.imFull div').textContent===longCue &&
                    getComputedStyle($('#scenePreviewLine')).fontSize==='24px'&&
                    Math.abs($('.as-banner').offsetTop-340)<1
                    ""","排版 · 长对白可展开全文，不缩字、不移动原生标题锚点");
                await Check("""
                    const input=$('#sceneDialogue');
                    input.value=longCue.slice(0,240);input.dispatchEvent(new Event('input'));$('#sceneBoxOpening').click();
                    return true
                    ""","排版 · 改为 240 字重算");
                await Wait("""
                    (()=>{
                       const line=$('#scenePreviewLine');
                       return line.textContent.length===240 && (line.scrollHeight<=line.clientHeight+1 ||
                        !$('.imFull').hidden && $('.imFull div').textContent===line.textContent) &&
                        getComputedStyle(line).fontSize==='24px'&&Math.abs($('.as-banner').offsetTop-340)<1
                    })()
                    ""","排版 · 240 字全显或可展开，保持字号和标题位置");
                await view.ExecuteScriptAsync("const cueInput=$('#sceneDialogue');cueInput.value=longCue;cueInput.dispatchEvent(new Event('input'));save(true)");
                await Wait("!dirty&&!busy&&!taskDesk.committing&&!$('#taskSend').disabled","排版 · 临时工程保存完成");
                client.HoldDeep=false;
                var layout=new ImageReview("",3,client).Result(store.Load("AutoFitLab"),
                    Encode(new{reply="画面密集，建议分段。",background="#131419",foreground="#151619",pageSize=24}));
                client.Answer=new(Encode(layout),null);
                await Check("""
                    window.photoHash=live.revision;
                    $('#taskMore').click();$('input[name=taskMode][value=review]').click();
                    $('#sceneArrange').click();
                    if($('#imAim').value!=='3'||!$('.imName').textContent.includes('对话框'))return false;
                    $('#imAnalyze').click();return true
                    ""","看图 · 工程图片附给第三章排版");
                await Wait("!$('#imageDesk').open&&$('#taskAttachments').textContent.includes('第3章')","看图 · 图片进入同一附图队列");
                await view.ExecuteScriptAsync("composeTest('按留白调整字距与对比度')");
                await Wait("!!$('#taskFlow [data-apply]')&&!!$('#taskFlow .imSwatch')&&live.revision===photoHash",
                    "看图 · 用户显式勾选预览时，先展示配色和分页，不自动写入");
                await view.ExecuteScriptAsync("$('#taskFlow [data-apply]').click()");
                await Wait("""
                    !taskDesk.committing&&live.revision!==photoHash&&p.ancientScenes[0].textColor==='#FFFFFF'&&
                    p.ancientScenes[0].boxColor==='#131419'&&p.ancientScenes[0].dialogue.includes(String.fromCharCode(10))&&
                    p.ancientScenes[0].dialogue.split(String.fromCharCode(10)).join('')===longCue&&!!$('#taskFlow article:last-of-type [data-undo]')
                    ""","看图 · 第三章应用分页与配色，正文一致");
                await view.ExecuteScriptAsync("$('#taskFlow article:last-of-type [data-undo]').click()");
                await Wait("!taskDesk.committing&&live.revision===photoHash&&p.ancientScenes[0].dialogue===longCue","看图 · 撤销恢复原工程哈希");
                await DropImageUi(host,view,client,Wait,Check,CapturePreflight);
                await ConcurrentUi(view,client,store,Wait,Check);
                await QuickButtonsUi(view,Wait,Check);
                await Check("""
                    const toggle=$('#taskAutoDeploy');
                    if(toggle.disabled||toggle.getAttribute('aria-pressed')!=='false')return false;
                    toggle.click();return true
                    ""","助手 默认不自动替换，显式开启");
                await Wait("$('#taskAutoDeploy').getAttribute('aria-pressed')==='true'&&!$('#taskAutoDeploy').disabled","助手 自动编译替换偏好已启用");
                if(!AiSettings.Read(File.ReadAllText(Path.Combine(dir,"ai_providers.json"))).AutoDeploy)
                    throw new InvalidDataException("自动替换偏好未写入隔离配置");
                client.Answer=new(Encode(new StudioAnswer("头像已叠框，标题上移。",[
                    new("ancient","1","showAvatar","true"),new("ancient","1","avatarSize","128"),
                    new("ancient","1","avatarGap","-24"),new("ancient","1","titleY","-18")])),null);
                await view.ExecuteScriptAsync("composeTest('把头像放大贴紧对话框左侧，把标题移开别挡脸')");
                await Wait("""
                    !taskDesk.awaitingResult&&!taskDesk.committing&&p.ancientScenes[0].avatarSize===128&&
                    p.ancientScenes[0].avatarGap===-24&&p.ancientScenes[0].titleY===-18&&
                    $('#taskFlow article:last-of-type .aiAnswer')?.innerText.includes('⚡ 已自动编译并替换进游戏')
                    ""","助手 模拟模型排版 → 合并 → 完整生成 → 模拟安装回执");
                if(installs.Single().AncientScenes.Single() is not {AvatarSize:128,AvatarGap:-24,TitleY:-18,BoxX:12})
                    throw new InvalidDataException("自动替换未使用合并后的最新工程");
                await view.ExecuteScriptAsync("$('#taskAutoDeploy').click()");
                await Wait("$('#taskAutoDeploy').getAttribute('aria-pressed')==='false'&&!$('#taskAutoDeploy').disabled","助手 关闭自动替换");
                await view.ExecuteScriptAsync("$('#top [data-act=quickReplace]').click()");
                await Wait("!live.uploading&&$('#liveBar').innerText.includes('隔离测试替换')","顶栏 真实 quickReplace 路由，模拟安装");
                if(installs.Count!=2)throw new InvalidDataException("重复安装");
                await view.ExecuteScriptAsync("composeTest('直接实装到游戏')");
                await Wait("""
                    $('#taskFlow article:last-of-type[data-state=answered] .aiAnswer')?.innerText.includes('⚡ 已自动编译并替换进游戏')&&
                    !taskDesk.awaitingResult&&!$('#taskSend').disabled
                    ""","助手 开关关闭后仅按明确指令替换当前版本");
                if(installs.Count!=3)throw new InvalidDataException("指令替换次数错误");
                var (manual,baseRevision)=store.ReadLatest("MergeLab");
                var external=store.Load(manual.Id);
                external.AncientScenes.Single().TitleX=17;
                store.Save(external);
                manual.AncientScenes.Single().BoxWidth=950;
                await view.ExecuteScriptAsync($"""
                    api('quickReplace',{Encode(new{project=manual,revision=baseRevision})}).then(result=>window.replaceRevision=result.revision)
                    """);
                await Wait("!!window.replaceRevision","quickReplace 旧快照与并发手改合并并落盘");
                var (merged,head)=store.ReadLatest(manual.Id);
                if(installs.Count!=4 || installs[^1].AncientScenes.Single() is not {BoxWidth:950,TitleX:17,AvatarGap:-24} ||
                    Encode(merged)!=Encode(installs[^1]) || await view.ExecuteScriptAsync("window.replaceRevision")!=Encode(head))
                    throw new InvalidDataException("quickReplace 合并后的模拟安装与落盘版本不一致");
                await view.ExecuteScriptAsync("workshopAI.settings()");
                await Wait("!!$('#cfg-model')&&!!$('#cfg-fastMode')","模型设置显示");
                await Check("""
                    $('#cfg-model').value='missing-model';$('#cfg-effort').value='xhigh';$('#cfg-fastMode').checked=true;
                    $('[data-provider=resetModel]').click();
                    return $('#cfg-model').value==='' && $('#cfg-effort').value==='none' && !$('#cfg-fastMode').checked &&
                       $('[data-provider=models]').offsetWidth>0 && $('#profileFields').scrollWidth<=$('#profileFields').clientWidth+1
                    ""","本机恢复默认清除模型、档位、加速，无横向溢出");
                await view.ExecuteScriptAsync("""
                    window.confirm=()=>false;
                    $('[data-provider=testReply]').click()
                    """);
                await Check("return $('#cfgResult').innerText.includes('已恢复')","取消实测不发送");
                await view.ExecuteScriptAsync("window.confirm=()=>true;$('[data-provider=testReply]').click()");
                await Wait("$('#cfgResult').innerText.includes('文字实测通过')","实测按钮收到模拟 OK，无工程信息");
                await Check("return uiErrors.length?uiErrors:true","无脚本错误");
                result=0;
            }
            catch(Exception e){log.WriteLine("FAIL "+e);}
            finally {host.Close();}
        };
        Application.Run(host);
        return result;
    }

    static async Task ConcurrentUi(WebView2 view,WorkspaceTests.Client client,ProjectStore store,
                                   Func<string,string,Task> wait,Func<string,string,Task> check)
    {
        var sample=WorkspaceTests.Sample();
        sample.Id="MergeLab";
        sample.Framework.Clear();
        sample.AncientScenes[0].Dialogue="在星光下会合。";
        await view.ExecuteScriptAsync($"ancientHall.openAct(1);project({Encode(sample)},false,'ancients');save(true)");
        const string idle="!busy&&!dirty&&!live.saving&&!taskDesk.awaitingResult&&!taskDesk.committing&&!$('#taskSend').disabled";
        await wait(idle+"&&!!live.revision&&!!$('#sceneBoxTab')&&!$('#taskFlow article')&&!$('#toast.error')","并发同步 · 独立先古工程就绪");
        await view.ExecuteScriptAsync("$('#sceneBoxTab').click()");
        await wait("$('#sceneBoxHost')?.offsetWidth>0","并发同步 · 位置滑杆已挂载");
        client.HoldDeep=true;
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Release=release;
        client.Answer=new(Encode(new StudioAnswer("已调整布局和图标",[new("ancient","1","boxY","-8")]){
            IconJobs=[new("relic","Ancient1_Test","蓝色星环")]
        }),null);
        await check("""
            window.mergeProbe={reads:0,alerts:[],initial:live.revision,png:p.items[0].png};
            mergeProbe.changeX=value=>{
             const input=$('#sceneBoxX');input.focus();input.value=value;
             input.dispatchEvent(new Event('input',{bubbles:true}))
            };
            mergeProbe.observer=new MutationObserver(records=>{
             for(const r of records)if(r.target.matches('#toast.error,[data-issue=true]')||
                (r.target.id==='toast'?r.oldValue?.includes('error'):r.oldValue==='true'))
              mergeProbe.alerts.push(r.target.textContent)
            });
            for(const id of ['#toast','#liveSync'])mergeProbe.observer.observe($(id),
             {attributeFilter:[id==='#toast'?'class':'data-issue'],attributeOldValue:true});
            composeTest('按设计方案完善第一章场景');return true
            ""","并发同步 · 发起模型请求，监测错误与同步警示");
        await wait("taskDesk.awaitingResult&&$('#taskPhase').innerText.includes('核对费用')","并发同步 · 模型处理中");
        await check("""
            mergeProbe.changeX(6);busy=true;
            return dirty&&p.ancientScenes[0].boxX===6&&live.revision===mergeProbe.initial
            ""","并发同步 · 模型返回前拖动滑杆，保留未保存编辑");
        release.SetResult();
        await wait("!!$('#taskFlow article[data-state=applied]')&&dirty&&taskDesk.awaitingResult&&mergeProbe.reads===0",
            "并发同步 · 临时忙碌仅暂停拉取，已写入任务仍在队列");
        client.HoldDeep=false;
        client.Release=null;
        await view.ExecuteScriptAsync("busy=false");
        await wait(idle+"&&live.revision!==mergeProbe.initial&&p.ancientScenes[0].boxY===-8&&p.items[0].png!==mergeProbe.png",
            "并发同步 · 自动接收纵移和新图，合并横移并后台保存");
        var (revision,saved)=store.Sync(sample.Id,null);
        if(saved is null || saved.AncientScenes.Single() is not {BoxX:6,BoxY:-8} || saved.Items[0].Png==sample.Items[0].Png)
            throw new InvalidDataException("后台合并未写入临时工程");
        await check($$"""
            return mergeProbe.reads===1&&live.revision==={{Encode(revision)}}&&document.activeElement===$('#sceneBoxX')&&
             $('#sceneBoxX').value==='6'&&p.ancientScenes[0].boxX===6||
             [mergeProbe.reads,live.revision,{{Encode(revision)}},document.activeElement?.id,$('#sceneBoxX')?.value,p.ancientScenes[0].boxX]
            ""","并发同步 · 只取一次结果，焦点与滑杆值不变，画面版本与磁盘一致");

        // Hold the normal poll until the click to ensure the editor submits its old revision.
        await view.ExecuteScriptAsync("busy=true;mergeProbe.changeX(11)");
        saved.AncientScenes[0].BoxScale=92;
        store.Save(saved);
        await check($$"""
            if(live.revision!=={{Encode(revision)}}||!dirty)return false;
            busy=false;$('#top [data-act=save]').click();return true
            ""","并发同步 · 磁盘先更新缩放，页面携旧版本点击保存");
        await wait(idle+"&&!!$('#sceneBoxX')&&p.ancientScenes[0].boxScale===92&&p.ancientScenes[0].boxX===11&&p.ancientScenes[0].boxY===-8",
            "并发同步 · 保存响应吸收后台缩放，三项调整共存");
        await check("""
            busy=true;mergeProbe.changeX(12);
            openDialog('同步测试','<input id="mergeDraft" value="未提交文字" autofocus>');
            return dirty&&modal.open
            ""","并发同步 · 再次手调并打开编辑弹窗");
        var newer=store.Load(sample.Id);
        newer.AncientScenes[0].Subtitle="群星";
        store.Save(newer);
        await view.ExecuteScriptAsync("busy=false;live.check(true)");
        await wait(idle+"&&modal.open&&$('#mergeDraft').value==='未提交文字'&&p.ancientScenes[0].subtitle==='群星'&&p.ancientScenes[0].boxX===12",
            "并发同步 · 轮询自动融合，不关闭弹窗、不丢输入");
        client.Answer=new(Encode(new StudioAnswer("已调整名称",[new("relic","Ancient1_Test","zh",Encode("星轨"))])),null);
        await view.ExecuteScriptAsync("modal.close();composeTest('按第二份方案更新云环')");
        await wait(idle+"&&p.items[0].zh==='星轨'&&document.querySelectorAll('#taskFlow [data-undo]').length===2",
            "并发同步 · 无需重新载入即可继续发送");
        await view.ExecuteScriptAsync("$('#taskFlow article:first-of-type [data-undo]').click()");
        await wait(idle+"&&!!$('#hallPlay')&&p.items[0].png===mergeProbe.png&&p.ancientScenes[0].boxY===0&&!!$('#taskFlow article[data-state=undone]')",
            "并发同步 · 跨轮撤销恢复第一轮前的图标和纵向位置");
        var (final,project)=store.Sync(sample.Id,null);
        if(project!.AncientScenes.Single() is not {BoxX:12,BoxY:0,BoxScale:92,Subtitle:"群星"} ||
           project.Items[0].Zh!="星轨"||project.Items[0].Png!=sample.Items[0].Png)
            throw new InvalidDataException("跨轮撤销丢失独立修改");
        await check($$"""
            mergeProbe.observer.disconnect();
            const s=p.ancientScenes[0];
            return !mergeProbe.alerts.length&&!uiErrors.length&&!$('.lvWarn')&&!$('#hallPlay').disabled&&
             live.revision==={{Encode(final)}}&&s.boxX===12&&s.boxScale===92&&s.subtitle==='群星'&&p.items[0].zh==='星轨'||
             [mergeProbe.alerts,uiErrors,live.revision]
            ""","并发同步 · 保留手动参数、外部字段及第二轮名称，部署可用，无红条或确认弹窗");
    }

    static async Task DropImageUi(Form host,WebView2 view,WorkspaceTests.Client client,Func<string,string,Task> wait,
                                  Func<string,string,Task> check,Func<string,Task> capture)
    {
        host.ClientSize=new Size(1920,1080);
        var sample=WorkspaceTests.Sample();
        sample.Id="DropImageLab";sample.Name="星海巡礼";
        sample.Framework.Clear();
        sample.Items[0].ArtFit=new("contain","top",80);
        sample.AncientScenes[0].Background=Artwork.Card;
        sample.AncientScenes[0].Name="观星者";
        sample.AncientScenes[0].Dialogue="请收下这道星光。\n愿它照亮你的前路。";
        await view.ExecuteScriptAsync($"project({Encode(sample)},false,'relic');save(true)");
        await wait("!dirty&&!!live.revision&&!$('#taskSend').disabled&&$('input[name=taskMode][value=direct]').checked",
            "丢图 · 独立模拟工程已保存");
        await check("""
            window.dropStart=live.revision;
            window.dropFiles=(selector,files,paste=false)=>{
             const data=new DataTransfer();
             for(const f of files)data.items.add(f);
             const e=paste?new ClipboardEvent('paste',{bubbles:true,cancelable:true,clipboardData:data}):
              new DragEvent('drop',{bubbles:true,cancelable:true,dataTransfer:data});
             $(selector).dispatchEvent(e);
             return e.defaultPrevented
            };
            const canvas=document.createElement('canvas');
            canvas.width=240;canvas.height=136;
            const g=canvas.getContext('2d');
            g.fillStyle='#164664';g.fillRect(0,0,240,136);
            g.fillStyle='#fceba9';g.beginPath();g.arc(120,68,45,0,2*Math.PI);g.fill();
            const bytes=Uint8Array.from(atob(canvas.toDataURL('image/jpeg').split(',')[1]),v=>v.charCodeAt(0));
            window.jpegFixture=new File([bytes],'雾月.jpg',{type:'image/jpeg'});
            return dropFiles('#taskBar',[jpegFixture])&&!$('#imageDesk').open
            ""","丢图 · 拖到工具栏，不切换工作模式");
        await wait("""
            !$('#taskSend').disabled&&$('#taskAttachments').innerText.includes('240 × 136')&&
            $('#taskAttachments img')?.naturalWidth===240&&$('#taskAttachments img').src.startsWith('data:image/png;base64,')
            ""","丢图 · JPEG 无缩放转 PNG，显示原尺寸");
        client.Answer=new("local routing required",null);
        await view.ExecuteScriptAsync("""
            window.convertedImage=$('#taskAttachments img').src.split(',')[1];
            composeTest('',true)
            """);
        const string done="!!$('#taskFlow article:last-of-type[data-state=applied] [data-undo]')&&!taskDesk.committing&&!$('#taskSend').disabled";
        await wait(done+"&&p.items[0].png===convertedImage&&p.items[0].artFit.mode==='cover'&&$('#taskAttachments').hidden",
            "丢图 · 无文字 Enter 直接替换焦点遗物，恢复自动铺满并刷新");
        const string undo="$('#taskFlow article:last-of-type [data-undo]').click()";
        const string restored="!taskDesk.committing&&live.revision===dropStart&&!$('#taskSend').disabled&&!!$('#taskFlow article:last-of-type[data-state=undone]')";
        await view.ExecuteScriptAsync(undo);
        await wait(restored+"&&p.items[0].artFit.mode==='contain'","丢图 · 撤销还原源图与适配元数据");
        await check("""
            updateBatch([p.items[0]],true);
            $('#taskMore').click();$('#taskStrict').click();
            return dropFiles('#taskPrompt',[imageDesk.asFile(p.ancientScenes[0].background)],true)
            ""","丢图 · 已选条目下 Ctrl+V 可直接附 PNG");
        await wait("!$('#taskSend').disabled&&!!$('#taskAttachments img')?.naturalWidth","丢图 · PNG 进入输入框");
        await view.ExecuteScriptAsync("composeTest('换上这张图并铺满')");
        await wait(done+"&&p.items[0].png===p.ancientScenes[0].background&&p.items[0].artFit.mode==='cover'",
            "丢图 · 严格已选时原图无损直用");
        await view.ExecuteScriptAsync(undo);
        await wait(restored,"丢图 · 换图撤销哈希还原");
        int generated=client.Images;
        client.Answer=new(Encode(new StudioAnswer("已按参考图制作独立图标，替换第一章头像并开启对话显示。",
            [new("ancient","1","showAvatar","true")]){IconJobs=[new("ancient","1","头像：原创金色星环，青色宝石")]}),null);
        await check("""
            $('#taskMore').click();$('#taskStrict').click();
            return !$('#taskStrict').checked&&dropFiles('#taskPrompt',[imageDesk.asFile(p.items[0].png)])
            ""","丢图 · 关闭严格范围后，勾选条目作为焦点");
        await wait("!$('#taskSend').disabled&&!!$('#taskAttachments img')?.naturalWidth","丢图 · 衍生图参考已就绪");
        await view.ExecuteScriptAsync("composeTest('根据这个图制作独立图标并替换第一章头像',true)");
        await wait(done+"&&p.ancientScenes[0].showAvatar&&!!p.ancientScenes[0].avatar&&!!$('#taskFlow article:last-of-type [data-icons] img')?.naturalWidth",
            "丢图 · 模拟多模态 edits + iconJobs 一轮完成，自动写入并显示缩略图");
        if(client.Images!=generated+1 || client.Attached.Length!=1 || !client.LastPrompt.Contains("ancientTemplates") ||
            !client.LastPrompt.Contains("@img1") || !client.LastPrompt.Contains("根据这个图制作独立图标并替换第一章头像"))
            throw new InvalidOperationException("衍生生图调用次数或多模态输入不符");
        await check("""
            updateBatch(chosen(),false);go('home');
            return dropFiles('#taskComposer',[imageDesk.asFile(p.items[0].png),imageDesk.asFile(p.ancientScenes[0].background),jpegFixture])
            ""","丢图 · 同时拖入 PNG、JPEG，保留顺序");
        await wait("!$('#taskSend').disabled&&document.querySelectorAll('#taskAttachments img').length===3","丢图 · 三张图片按序显示");
        await check("""
            $('#taskAttachments [data-unattach="2"]').click();
            const pics=[...document.querySelectorAll('#taskAttachments figure')];
            const controls=['#taskBar','#taskComposer','#taskAttachments'];
            if(controls.some(s=>$(s).scrollWidth>$(s).clientWidth+2))return '输入栏溢出';
            return pics.length===2&&pics[0].innerText.includes('图1')&&pics[1].innerText.includes('图2')&&$('#taskAuthority').offsetWidth>0
            ""","丢图 · × 即时移除，状态与缩略图无横向溢出");
        await wait("!$('#toast').classList.contains('visible')&&[...document.querySelectorAll('#taskAttachments img')].every(i=>i.naturalWidth>0)",
            "丢图 · 截图前预览完成");
        await view.ExecuteScriptAsync(undo);
        await wait(restored+"&&!p.ancientScenes[0].avatar","丢图 · 衍生图与显示状态一键撤销，原工程字节哈希一致");
        await DialogueUi(host,view,client,wait,check,capture);
        await check("""
            const rows=taskTransport;
            const found=['send','apply','undo','retry','retryFast'].every(e=>rows.some(r=>r.endpoint===e));
            return found&&rows.some(r=>r.mode==='direct'&&r.strict&&r.images===1&&r.selected===1)&&
             rows.every(r=>!r.project&&r.revision&&!r.endpoint.startsWith('pre'))||rows
            ""","全链路 · 发送、双档重试、应用和撤销只传 revision，无 project 上传或预提交");
    }

    static async Task DialogueUi(Form host,WebView2 view,WorkspaceTests.Client client,Func<string,string,Task> wait,
                                 Func<string,string,Task> check,Func<string,Task> capture)
    {
        host.ClientSize=new Size(2560,1440);
        await view.ExecuteScriptAsync("$('#taskClear').click();ancientHall.openAct(1);go('ancients')");
        await wait("!!$('#sceneBoxTab')&&!$('#taskSend').disabled&&!$('#taskFlow article')&&$('#taskAttachments').hidden",
            "对话框 · 第一章工作台与空白对话");
        await view.ExecuteScriptAsync("$('#sceneBoxTab').click()");
        await wait("$('#sceneBoxHost').offsetWidth>0&&$('#scenePreviewLine').innerText.includes('星光')",
            "对话框 · 可见开场台词");
        await check("""
            window.bubbleRect=()=>{
             const b=$('.as-bubble').getBoundingClientRect(),f=$('#scenePreview').getBoundingClientRect();
             return [(b.left+b.width/2-f.left)/f.width,(b.top+b.height/2-f.top)/f.height,b.width/f.width]
            };
            window.baseBubble=bubbleRect();
            for(const [name,min,max,value] of [['X',-80,80,4],['Y',-85,45,-10],['Scale',40,200,82]]){
             const field=$('#sceneBox'+name);
             if(field.type!=='range'||+field.min!==min||+field.max!==max)return name;
             field.value=value;field.dispatchEvent(new Event('input',{bubbles:true}))
            }
            const s=p.ancientScenes[0],r=bubbleRect();
            return dirty&&s.boxX===4&&s.boxY===-10&&s.boxScale===82&&
             Math.abs(r[0]-baseBubble[0]-.04)<.006&&Math.abs(r[1]-baseBubble[1]+.1)<.006&&
             Math.abs(r[2]/baseBubble[2]-.82)<.005||[r,baseBubble]
            ""","对话框 · 拖动三滑杆，偏移按整个舞台计算，缩放以气泡中心为基准");
        await check("""
            const r=bubbleRect();
            for(let n=0;n<3;n++){$('#sceneNext').click();$('#scenePrev').click()}
            if(!bubbleRect().every((x,n)=>Math.abs(x-r[n])<.002))return '重复切换后坐标漂移';
            $('#sceneBoxReset').click();
            const s=p.ancientScenes[0];
            if(s.boxX||s.boxY||s.boxScale!==100||!$('#sceneBoxReset').disabled||
               !bubbleRect().every((x,n)=>Math.abs(x-baseBubble[n])<.002))return 'reset';
            save(true);return true
            ""","对话框 · 切换台词无漂移，重置 0 / 0 / 100，保留原文");
        await wait("!dirty&&live.revision===dropStart&&!live.uploading","对话框 · 重置落盘哈希一致");

        const string request="调整优化对话框位置 头像的话是这个图给我做这个角色头像";
        client.Answer=new("invalid-json",null);
        await view.ExecuteScriptAsync($"window.boxRequest={Encode(request)};dropFiles('#taskPrompt',[imageDesk.asFile(p.items[0].png)],true)");
        await wait("!$('#taskSend').disabled&&!!$('#taskAttachments img')?.naturalWidth","附图记忆 · 第一章附图可用");
        await view.ExecuteScriptAsync("window.failNextSend=true;composeTest(boxRequest,true)");
        await wait("!failNextSend&&!$('#taskSend').disabled&&$('#taskPrompt').value===boxRequest&&!!$('#taskAttachments img')&&!$('#taskFlow article')",
            "附图记忆 · 发送接口未受理，保留原文和附图");
        await view.ExecuteScriptAsync("$('#taskSend').click()");
        const string failed="!!$('#taskFlow article:last-of-type[data-state=failed] [data-retry]')&&!$('#taskSend').disabled";
        await wait(failed+"&&$('#taskAttachments').hidden","附图记忆 · 模拟模型失败，显示带图重试");
        await view.ExecuteScriptAsync("$('#taskFlow [data-draft]').click()");
        await wait("$('#taskPrompt').value===boxRequest&&$('#taskAttachments img')?.src.split(',')[1]===p.items[0].png",
            "附图记忆 · 取回需求恢复缩略图及原始 PNG");
        await view.ExecuteScriptAsync("$('#taskSend').click()");
        await wait(failed+"&&document.querySelectorAll('#taskFlow article[data-state=failed]').length===2",
            "附图记忆 · 取回后再次发送仍可重试");
        client.HoldDeep=true;
        await view.ExecuteScriptAsync("$('#taskFlow article:last-of-type [data-retry]').click()");
        await wait("!!$('#taskFlow article:last-of-type[data-state=running]')&&$('#taskPhase').innerText.includes('核对费用')&&$('#taskFastRetry').offsetWidth>0",
            "附图记忆 · 原档位携图重试，支持停止和改用极速");
        if(client.Effort!="xhigh"||!client.Attached.SequenceEqual([Artwork.Relic]))throw new InvalidDataException("重试原图或档位丢失");
        await view.ExecuteScriptAsync("$('#taskSend').click()");
        await wait("!!$('#taskFlow article:last-of-type[data-state=stopped] [data-fast]')&&!$('#taskSend').disabled",
            "附图记忆 · 停止后仍能带图极速重试");
        client.HoldDeep=false;
        client.Answer=new(Encode(new StudioAnswer("对话框上移 9%、向右 3%，缩至 90%。已用图 1 裁切头像并开启显示。",[
            new("ancient","1","boxX","3"),new("ancient","1","boxY","-9"),new("ancient","1","boxScale","90"),
            new("ancient","1","avatar",Encode("@img1")),new("ancient","1","showAvatar","true"),
            new("ancient","1","avatarFit",Encode(new ArtFit("cover","top",135)))])),null);
        await view.ExecuteScriptAsync("$('#taskFlow article:last-of-type [data-fast]').click()");
        await wait("""
            !!$('#taskFlow article:last-of-type[data-state=applied] [data-undo]')&&!taskDesk.committing&&
            $('#sceneBoxHost')?.offsetWidth>0&&$('#sceneAvatarImg')?.dataset.fitted==='avatar'&&$('#sceneAvatarImg').naturalWidth===256
            ""","对话框 · 同一轮完成定位、裁切人物头像与热刷新，保留对话框标签页");
        if(client.Effort!="low"||!client.Attached.SequenceEqual([Artwork.Relic])||!client.LastPrompt.Contains(request)||
            !client.LastPrompt.Contains("boxY")||!client.LastPrompt.Contains("avatarFit"))throw new InvalidDataException("极速重试缺少附图、意图或字段");
        await check("""
            const s=p.ancientScenes[0],r=bubbleRect();
            if(s.avatar!==p.items[0].png||!s.showAvatar||s.avatarFit.focus!=='top'||s.avatarFit.scale!==135)return 'avatar';
            if($('#sceneBoxX').value!=='3'||$('#sceneBoxY').value!=='-9'||$('#sceneBoxScale').value!=='90'||
               Math.abs(r[0]-.53)>.005||Math.abs(r[2]-784/1920*.9)>.005)return r;
            const rows=taskTransport.slice(-4);
            return rows.map(r=>r.endpoint).join(',')==='send,send,retry,retryFast'&&rows.every(r=>r.images===1)||rows
            ""","对话框 · 两次发送和两档重试均有 1 张图，滑杆、预览与工程一致");
        await view.ExecuteScriptAsync("""
            dropFiles('#taskPrompt',[imageDesk.asFile(p.items[0].png)]);
            $('#taskFlow').scrollTop=$('#taskFlow').scrollHeight
            """);
        await wait("!$('#toast').classList.contains('visible')&&!!$('#taskAttachments img')?.naturalWidth","对话框 · 缩略图与已写入态同屏");
        await check("""
            const hall=$('#ancientHall');
            hall.scrollTop+=$('#sceneTools').getBoundingClientRect().top-hall.getBoundingClientRect().top;
            const q=$('#taskFlow article:last-of-type .question').getBoundingClientRect();
            return q.top>=$('#taskFlow').getBoundingClientRect().top-1&&$('#sceneBoxHost').scrollWidth<=$('#sceneBoxHost').clientWidth+1
            ""","对话框 · 滑杆不溢出，需求与结果同屏");
        await capture("layout-drop-image-ai");
        await view.ExecuteScriptAsync("$('#taskFlow article:last-of-type [data-undo]').click()");
        await wait("!taskDesk.committing&&live.revision===dropStart&&!p.ancientScenes[0].avatar&&$('#sceneBoxScale')?.value==='100'&&$('#sceneBoxY')?.value==='0'",
            "对话框 · 一键撤销头像与位置，原始哈希及滑杆还原");

        // Four image turns exist (two failures, a stop, and the undone retry).
        // Repeat five times; only the oldest turn should lose its photo actions.
        client.Answer=new("invalid-json",null);
        await view.ExecuteScriptAsync("$('#taskAttachments [data-unattach]').click()");
        for(int i=5;i<=9;i++)
        {
            await view.ExecuteScriptAsync("$('#taskFlow article:first-of-type [data-retry]').click()");
            await wait($"document.querySelectorAll('#taskFlow article').length==={i}&&!$('#taskSend').disabled&&!!$('#taskFlow article:last-of-type[data-state=failed] [data-retry]')",
                "附图记忆 · 已缓存带图轮次 "+i);
        }
        await check("""
            const rows=$('#taskFlow').querySelectorAll('article');
            if(rows[0].querySelector('[data-retry]')||!rows[1].querySelector('[data-retry]'))return false;
            rows[0].querySelector('[data-draft]').click();
            if(!$('#taskAttachments').hidden||$('#taskPrompt').value!==boxRequest)return false;
            rows[1].querySelector('[data-draft]').click();
            return $('#taskAttachments img')?.src.split(',')[1]===p.items[0].png
            ""","附图记忆 · 仅保留最近 8 轮，旧轮次取回文字不冒用其他图片");
        await StageUi(view,wait,check,capture);
    }
}
