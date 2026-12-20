using Microsoft.Web.WebView2.WinForms;
namespace Maker.Core;

static partial class Smoke
{
    // Exercise the actual dialog without consulting an installed game or allowing any deployment.
    static async Task ModPreflightUi(WebView2 view,Func<string,string,Task> wait,Func<string,string,Task> check,Func<string,Task> capture)
    {
        await check("""
            const state=window.preflightTest={api,project:JSON.stringify(p),revision:live.revision,
              normal:'NewMod · 我的普通卡牌包',unsafe:'</textarea><i id="modInjected">测试 & 模组</i>',requests:0,writes:[]};
            api=async(route,data)=>{
              if(route==='ancientPreflight'){
                if(data.projectId!==p.id||Object.keys(data).length!==1)throw Error('预检参数错误');
                state.requests++;
                return {stamp:'fixture',mods:[state.normal],conflicts:[],pause:'',paused:'',...state.next}
              }
              if(['ancientPlay','ancientRestore','ancientValidate','save','build','game','deploy','mods'].includes(route)){
                state.writes.push(route);throw Error('测试禁止写入或启动游戏')
              }
              return state.api(route,data)
            };
            return !modal.open&&!live.uploading&&!dirty
            ""","工作台 预检使用隔离数据，不连接游戏");
        async Task Open(string fixture)
        {
            await view.ExecuteScriptAsync("preflightTest.next="+fixture+";$('#hallPlay').click()");
            await wait("!!$('#popup[open] #modPreflight')&&live.uploading","工作台 先古替换等待模组预检");
        }
        async Task Cancel()
        {
            await view.ExecuteScriptAsync("$('#modCancel').click()");
            await wait("!live.uploading&&!modal.open&&!$('#hallPlay').disabled","工作台 关闭预检并解除按钮占用");
        }
        try
        {
            await Open("{}");
            await check("""
                return $('#modList').readOnly&&$('#modList').value===preflightTest.normal&&
                  modal.innerText.includes('27 件')&&modal.innerText.includes('SpireWorkshopAncients')&&
                  !$('#modConfirm').disabled&&!$('#modPause')&&!$('#modRestore')
                ""","工作台 普通 NewMod 可保留并列出，不要求暂停");
            await Cancel();
            await Open("{conflicts:['重复的先古替换：OtherMod','旧版清单：OtherMod/OtherMod.json']}");
            await check("""
                return $('#modConflicts').readOnly&&$('#modConflicts').value===preflightTest.next.conflicts.join('\n\n')&&
                  !$('#modConfirm')&&!$('#modRestore')&&!$('#modPause')
                ""","工作台 冲突详情完整且无继续、暂停或恢复入口");
            await capture("layout-mod-conflict");
            await Cancel();
            await Open("{mods:['NewMod · 先古与卡牌'],pause:'NewMod/NewMod.json'}");
            await check("""
                const agree=$('#modPause'),submit=$('#modConfirm');
                if(agree.checked||!submit.disabled||!modal.innerText.includes(preflightTest.next.pause))return false;
                agree.click();
                if(submit.disabled)return false;
                agree.click();
                return submit.disabled&&!agree.checked
                ""","工作台 暂停本工程旧包必须显式勾选，取消勾选重新锁定");
            await capture("layout-mod-pause");
            await Cancel();
            await Open("{mods:[],paused:'NewMod/NewMod.json'}");
            await check("""
                return $('#modRestore').offsetWidth>0&&!$('#modPause')&&!$('#modConfirm').disabled&&
                  modal.innerText.includes(preflightTest.next.paused)
                ""","工作台 已暂停时提供恢复原包入口");
            await Cancel();
            await Open("{mods:[preflightTest.unsafe],conflicts:[preflightTest.unsafe]}");
            await check("""
                return !$('#modInjected')&&$('#modList').value===preflightTest.unsafe&&$('#modConflicts').value===preflightTest.unsafe
                ""","工作台 模组显示名与冲突详情不解析 HTML");
            await Cancel();
            await check("""
                return preflightTest.requests===5&&!preflightTest.writes.length&&!busy&&!dirty&&
                  JSON.stringify(p)===preflightTest.project&&live.revision===preflightTest.revision
                ""","工作台 五次取消无保存、部署、恢复或启动，工程与修订未变");
        }
        finally {await view.ExecuteScriptAsync("api=preflightTest.api;delete window.preflightTest");}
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
        await ModPreflightUi(view,wait,check,capture);
        await check("""
            for(const act of [3,2,1]){
              $('[data-hall-act="'+act+'"]').click();
              if(document.querySelectorAll('#hallGrid [data-hall-option][data-ready=true]').length!==9)return false;
            }
            return !p.items.length
            ""","工作台 三章各九项就绪，取消游戏替换不写入");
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
        await Js("project(window.fromWorkbench);delete window.fromWorkbench;go('cardShelf')");
        await wait("!!$('#galleryEdit')&&!!$('[data-gallery-item]')","工作台 已有卡牌可检索");
        await Js("$('#galleryEdit').click()");
        await wait("page==='card'&&current().kind==='card'","工作台 从图鉴直达编辑");
        await Js("go('overview')");
    }
}
