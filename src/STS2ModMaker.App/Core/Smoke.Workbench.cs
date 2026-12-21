using Microsoft.Web.WebView2.WinForms;
namespace Maker.Core;

static partial class Smoke
{
    static async Task QuickButtonsUi(WebView2 view,Func<string,string,Task> wait,Func<string,string,Task> check)
    {
        await check("""
            const state=window.replaceProbe={api,project:JSON.stringify(p),revision:live.revision,calls:[]};
            api=async(route,data)=>{
              if(['projectSync','preview','ancientCatalog','artFit','codex/tasks/state'].includes(route))return state.api(route,data);
              if(route!=='quickReplace')throw Error('意外路由：'+route);
              state.calls.push(data);
              if(data.id!==p.id||data.launchGame||data.project)throw Error('替换参数错误');
              return {locked:state.calls.length===1,message:state.calls.length===1?'游戏正在运行占用模组文件':'已部署：模拟目录 · PCK 未变',
                build:{id:p.id,log:'模拟构建日志'},revision:live.revision,packSkipped:true}
            };
            return !modal.open&&!live.uploading&&!dirty&&!!$('#hallLaunch')&&!!$('#top [data-act=game]')
            ""","工作台 独立游戏按钮，拦截替换请求");
        try
        {
            await view.ExecuteScriptAsync("$('#hallPlay').click()");
            await wait("!live.uploading&&!!$('[data-live=retryReplace]')&&!modal.open&&$('#liveBar').innerText.includes('游戏正在运行占用模组文件')",
                "工作台 模拟占用，显示关闭游戏后重试按钮，无预检弹窗");
            await view.ExecuteScriptAsync("$('[data-live=retryReplace]').click()");
            await wait("!live.uploading&&!$('[data-live=retryReplace]')&&$('#liveBar').innerText.includes('PCK 未变')","工作台 明确允许关闭后重试");
            await view.ExecuteScriptAsync("$('#top [data-act=quickReplace]').click()");
            await wait("!live.uploading&&replaceProbe.calls.length===3","工作台 顶栏和先古殿堂统一替换");
            await check("""
                return replaceProbe.calls.map(c=>c.closeGame).join(',')==='false,true,false'&&
                  !busy&&!dirty&&!modal.open&&JSON.stringify(p)===replaceProbe.project&&live.revision===replaceProbe.revision
                ""","工作台 三次请求不启动游戏，只有显式重试允许关闭游戏");
        }
        finally {await view.ExecuteScriptAsync("api=replaceProbe.api;delete window.replaceProbe;$('[data-live=dismiss]')?.click();buildResult=null;buildLog=''");}
    }

    static async Task WorkbenchUi(WebView2 view,Func<string,string,Task> wait,Func<string,string,Task> check,Func<string,Task> capture,Func<int,int,Task> resize)
    {
        Task<string> Js(string s)=>view.ExecuteScriptAsync(s);
        await wait("!!$('#workHome') && $('#taskPrompt').clientHeight>110","工作台 启动首页与多行输入框");
        await Js("window.fromWorkbench=p;emptyWorkbench()");
        await wait("page==='home'&&!activeProject&&!dirty&&!p.items.length && !!$('#workHome')","工作台 空项目无自动写入");
        await Task.Delay(350);
        await capture("layout-home-v4");
        await check("return !!$('#workHome [data-act=new]') && $('#workHome').scrollHeight<=$('#workHome').clientHeight+1 && !$('.wbTile.card')","工作台 首页空白操作与三个入口无需滚动");
        Note("工作台 输入框 "+await Js("[$('#taskPrompt').offsetWidth,$('#taskPrompt').offsetHeight,$('#assistant').clientWidth]"));
        await check("return $('#taskPrompt').clientWidth>$('#assistant').clientWidth*.9 && $('#taskPrompt').clientHeight>=110","工作台 输入宽度超过底栏九成");
        await Js("$('#composerFull').click()");
        await wait("$('#assistant').classList.contains('composerWriting')&&$('#taskPrompt').clientHeight>450","工作台 全屏写作");
        await Js("document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}))");
        await wait("!$('#assistant').classList.contains('composerWriting')","工作台 Esc 还原");
        await Js("$('#composerGrip').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowUp'}))");
        await wait("$('#taskPrompt').offsetHeight>=160","工作台 输入区增高");
        await Js("$('#composerGrip').dispatchEvent(new MouseEvent('dblclick'));$('.wbTile.wb-card').click()");
        await wait("!!$('#galleryUpgrade') && !p.items.length","工作台 卡牌空工程示例");
        await Js("$('#galleryUpgrade').click()");
        await check("return $('#galleryUpgrade').getAttribute('aria-pressed')==='true'&&!p.items.length","工作台 升级预览只读");
        await Task.Delay(250);
        await capture("layout-cards-v4");
        await Js("$('#nav [data-go=eventShelf]').click()");
        await wait("!!$('#galleryDetail .wgChoice') && !!$('#galleryImport')","工作台 事件分支和结果");
        await Task.Delay(250);
        await capture("layout-events-v4");
        await check("""
            const second=$('[data-gallery-page="1"]');
            second.click();
            return second!==$('[data-gallery-page="1"]')&&$('[data-gallery-page="1"]').getAttribute('aria-pressed')==='true'&&!dirty
            ""","工作台 事件第二屏只读切换");
        await Js("$('#ancientOpen').click()");
        await wait("$('#ancientHall')?.dataset.ready==='true'","工作台 直达先古殿堂");
        await check("""
            for(const act of [3,2,1]){
              $('[data-hall-act="'+act+'"]').click();
              if(document.querySelectorAll('#hallGrid [data-hall-option][data-ready=true]').length!==9)return false;
            }
            return !p.items.length
            ""","工作台 三章各九项就绪，浏览不写入");
        await Task.Delay(300);
        await capture("layout-ancients-v4");
        await Js("$('#hallDraw').click()");
        await check("""
            const ids=[...document.querySelectorAll('#hallTrial [data-hall-pick]')].map(n=>n.dataset.hallPick);
            return ids.length===3&&new Set(ids).size===3&&!$('#hallTrial [data-ready=false]')
            ""","工作台 三个不同的可用选项");
        await Js("$('[data-hall-pick]').click()");
        await wait("!!$('#hallResult')&&!p.items.length&&!dirty","工作台 试选结果不污染工程");
        await Task.Delay(250);
        await capture("layout-pick-v4");
        await Js("$('#hallOriginals').click()");
        await wait("document.querySelectorAll('[data-hall-original]').length>=8 && !!$('[data-native-reward]')","工作台 原版先古列表和奖励");
        await Task.Delay(300);
        await capture("layout-originals-v4");
        await check("""
            for(const b of document.querySelectorAll('[data-hall-original]')){
                b.click();
                if(/[{}]/.test($('#hallNativeGrid').textContent))return false;
            }
            return true
            ""","工作台 原版奖励无残留占位符");
        await resize(1280,720);
        await check("""
            for(const k of ['ancients','cardShelf','eventShelf','relicShelf','home']){
              if(k!=='ancients')go(k);
              for(const n of document.querySelectorAll('#workHome,#nav,#workGallery,#ancientHall,#main,#assistant,#taskComposer')){
                if(n.clientWidth&&n.scrollWidth>n.clientWidth+1)return [k,n.id,n.scrollWidth,n.clientWidth]
              }
            }
            return !dirty&&!p.items.length
            ""","工作台 1280×720 无横向溢出");
        await Js("go('ancients')");
        await wait("!!$('[data-hall-add]')","工作台 单项加入入口");
        await Js("""
            $('[data-hall-act="2"]').click();
            [...document.querySelectorAll('#hallGrid article')].find(a=>a.querySelector('h3').textContent==='圣盾').querySelector('[data-hall-add]').click();
            """);
        await wait("page==='relic'&&current().zh==='圣盾'&&p.items.length===2&&p.items.some(i=>i.kind==='card')&&dirty&&!activeProject","工作台 单选圣盾带关联卡仅在内存编辑");
        await resize(1440,900);
        await Js("ancientHall.openAct(1);go('ancients')");
        await wait("!!$('#sceneName')&&!!$('#hallCheck')&&!!$('[data-hall-icon]')","工作台 遗物快换、分章场景与生效检查入口");
        await Js($$"""
            window.dropFixture=(node,base64)=>{
              const data=new DataTransfer();
              data.items.add(new File([Uint8Array.from(atob(base64),b=>b.charCodeAt(0))],'test.png',{type:'image/png'}));
              node.dispatchEvent(new DragEvent('drop',{dataTransfer:data,bubbles:true,cancelable:true}))
            };
            window.testIcon='{{Artwork.Relic}}';
            if($('#sceneToggle').getAttribute('aria-expanded')==='false')$('#sceneToggle').click();
            $('#sceneName').value='测试引路人';$('#sceneName').dispatchEvent(new Event('input',{bubbles:true}));
            dropFixture($('#sceneBackground'),'{{Artwork.Card}}');
            dropFixture($('#scenePortrait'),testIcon);
            dropFixture([...document.querySelectorAll('#hallGrid article')].find(a=>a.querySelector('h3').textContent==='幸运硬币'),testIcon);
            """);
        await wait("$('#sceneBackgroundImg')?.naturalWidth===768&&$('#scenePortraitImg')?.naturalWidth===256&&$('#hallGrid .ah-seal img')?.naturalWidth===256&&p.items.length===3&&dirty","工作台 背景立绘与先古图标拖入即见，首次只添加该件");
        await capture("layout-ancient-edit-v5");
        await check("""
            $('[data-hall-act="2"]').click();
            if($('#sceneName').value||$('#scenePortraitImg').getAttribute('src'))return false;
            $('[data-hall-act="1"]').click();
            const coin=p.items.find(i=>i.zh==='幸运硬币');
            return $('#sceneName').value==='测试引路人'&&coin.png===testIcon&&$('#scenePortraitImg').src.endsWith(testIcon)
            ""","工作台 换章不串图，再次查看原图和名");
        await Js("""
            const replay=structuredClone(p);replay.items.find(i=>i.zh==='幸运硬币').desc='效果回读 35 金币';
            workbench.changed(p,replay,false);p=replay;render(true);
            """);
        await wait("!!$('#hallGrid .ah-seal img') && $('#hallGrid').innerText.includes('效果回读 35 金币')","工作台 模拟合并后效果及图标刷新，不读旧模板");
        await Js("go('home')");
        await check("""
            return !!$('[data-wb-act="1"]')&&!!$('#wbVerify')&&$('#wbCanvas').innerText.includes('测试引路人')&&
              $('#wbCanvas').innerText.includes('说明')&&$('#workHome').scrollWidth<=$('#workHome').clientWidth+1
            ""","工作台 首页展示分章画面、已改字段和实际工程内容");
        await Task.Delay(230);
        await capture("layout-changes-v5");
        await Js("go('cardShelf')");
        await wait("!!$('#galleryArt')","工作台 图鉴一键换图");
        await Js("dropFixture($('.wgCover'),testIcon)");
        await wait("$('.wgCover img')?.naturalWidth===256&&p.items.find(i=>i.kind==='card').png===testIcon","工作台 关联卡图鉴原位换图");
        await Js("delete window.dropFixture;delete window.testIcon;");
        await MarqueeUi(view,wait,check);
        await Js("project(window.fromWorkbench);delete window.fromWorkbench;go('cardShelf')");
        await wait("!!$('#galleryEdit')&&!!$('[data-gallery-item]')","工作台 已有卡牌可检索");
        await Js("$('#galleryEdit').click()");
        await wait("page==='card'&&current().kind==='card'","工作台 从图鉴直达编辑");
        await Js("go('overview')");
    }

    static async Task MarqueeUi(WebView2 view,Func<string,string,Task> wait,Func<string,string,Task> check)
    {
        Task<string> Js(string s)=>view.ExecuteScriptAsync(s);
        await check("""
            const card=template.items.find(i=>i.kind==='card');
            const sample={...structuredClone(template),id:'MarqueeTest'+Date.now(),items:[]};
            for(let n=0;n<12;n++)sample.items.push({...structuredClone(card),id:'Card'+n,customExtraMembers:'private int counter;'});
            project(sample,false);
            window.dragTest={
              sent:JSON.stringify(p),
              point(target,kind,x,y){
                target.dispatchEvent(new PointerEvent('pointer'+kind,{clientX:x,clientY:y,pointerId:1,pointerType:'mouse',bubbles:true}))
              },
              key(key,ctrlKey=false){
                document.dispatchEvent(new KeyboardEvent('keydown',{key,ctrlKey,bubbles:true,cancelable:true}))
              }
            };
            save(true);
            return !!$('.pillarList .quickDelete')&&!!$('#multiActions')
            ""","多选 独立测试工程与快捷删除入口");
        await wait("!dirty&&!!live.revision","多选 初始工程已保存");
        await Js("""
            (()=>{
              dragTest.before=live.revision;
              const lane=$('.pillar[data-kind=card] .pillarList'),r=lane.getBoundingClientRect();
              dragTest.point(lane,'down',r.left+2,r.top+2);
              dragTest.point(lane,'move',r.left+85,r.bottom-2)
            })()
            """);
        await wait("!$('#selectionBox').hidden&&$('.pillar[data-kind=card] .pillarList').scrollTop>50&&chosen().length>=2",
            "多选 WebView2 真实布局下拉框与边缘自动滚屏");
        await check("""
            const lane=$('.pillar[data-kind=card] .pillarList'),r=lane.getBoundingClientRect();
            dragTest.point(lane,'up',r.left+85,r.bottom-2);
            const n=chosen().length;
            if($('#multiActions').hidden||!$('.overviewItem [data-pick]').checked)return false;
            $('#overviewFilter').focus();dragTest.key('Delete');$('#overviewFilter').blur();
            if(p.items.length!==12)return false;
            dragTest.key('Delete');
            return p.items.length===12-n&&!!$('#undoDelete')&&!chosen().length
            ""","多选 输入框键盘保护与 Delete 立即批量删除");
        await wait("!dirty&&live.revision!==dragTest.before","多选 批量删除已自动保存");
        await Js("dragTest.key('z',true)");
        await wait("!dirty&&live.revision===dragTest.before&&JSON.stringify(p)===dragTest.sent&&chosen().length>=2",
            "多选 Ctrl+Z 恢复勾选、图片、代码及磁盘哈希");
        await check("""
            $('#multiClear').click();
            go('card');
            const line=$('.editTabs .tabs'),first=line.querySelector('[data-pick]');
            const r=first.getBoundingClientRect(),x=r.left+3,y=r.top+3;
            dragTest.point(first,'down',x,y);
            dragTest.point(line,'move',x+40,y);
            dragTest.point(line,'up',x+40,y);
            if(!first.checked)return false;
            line.querySelector('.quickDelete').click();
            if(p.items.length!==11)return false;
            $('#undoDelete').click();
            return chosen().length===1&&JSON.stringify(p)===dragTest.sent
            ""","多选 横向标签滑选、单删、点击撤销");
        await wait("!dirty&&live.revision===dragTest.before","多选 连续快删与撤销保存完成");
        await Js("delete window.dragTest");
    }
}
