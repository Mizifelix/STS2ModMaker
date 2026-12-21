using Microsoft.Web.WebView2.WinForms;
using static Maker.Core.Workspace;
namespace Maker.Core;

static partial class Smoke
{
    // Dispatch trusted mouse input: synthetic DOM events cannot own a pointer capture.
    static async Task StageUi(WebView2 view,Func<string,string,Task> wait,Func<string,string,Task> check,Func<string,Task> capture)
    {
        var sample=WorkspaceTests.Sample();
        sample.Id="StageLab";
        sample.Name="星海巡礼";
        sample.Framework.Clear();
        var scene=sample.AncientScenes[0];
        scene.Name="观星者";
        scene.Subtitle="引渡长夜之人";
        scene.Dialogue="请收下这道星光，让它照亮你的前路。";
        scene.Portrait="";
        scene.Avatar=Artwork.Relic;
        scene.Background=Artwork.Card;
        scene.ShowAvatar=true;
        using(var image=new Bitmap(480,160))
        using(var png=new MemoryStream())
        {
            using(var g=Graphics.FromImage(image))
            {
                g.FillRectangle(Brushes.LightGoldenrodYellow,60,20,360,120);
                g.FillRectangle(Brushes.MidnightBlue,62,24,356,112);
            }
            image.Save(png,System.Drawing.Imaging.ImageFormat.Png);
            scene.DialogueBox=Convert.ToBase64String(png.ToArray());
        }
        Task<string> Js(string command)=>view.ExecuteScriptAsync(command);
        await Js($"ancientHall.openAct(1);project({Encode(sample)},false,'ancients');save(true)");
        await wait("!dirty&&!!live.revision&&!!$('#sceneBoxTab')&&$('#sceneDialogueBoxImg').naturalWidth===1024",
            "拖拽舞台 · 独立工程与横版底图已就绪");
        await Js("""
            $('#sceneBoxTab').click();
            window.directProbe={
              revision:live.revision,
              rect:q=>$(q).getBoundingClientRect(),
              unit:()=>$('#scenePreview').clientWidth/1920,
              slider:name=>+$('#scene'+name).value
            };
            $('#ancientStudio').scrollIntoView({block:'nearest'});
            """);
        await wait("directProbe.rect('#scenePreview').width>0&&Math.abs(directProbe.rect('.as-stage').width-$('#scenePreview').clientWidth)<1",
            "拖拽舞台 · 1920×1080 比例就绪");
        await check("""
            const {rect,unit}=directProbe,b=rect('.as-balloon'),a=rect('.as-avatar'),skin=rect('#sceneDialogueBoxImg');
            directProbe.base=[b.x,b.y,b.width,b.height];
            return $('#scenePreview').tagName==='DIV'&&!!$('#scenePreview button.as-zoom')&&
             Math.abs(b.width/unit()-680)<1&&Math.abs(b.height/unit()-76)<1&&
             Math.abs(a.width/unit()-76)<1&&Math.abs((b.x-a.right)/unit()-12)<1&&
             Math.abs(skin.width-b.width)<1&&Math.abs(skin.height-b.height)<1&&
             getComputedStyle($('#sceneDialogueBoxImg')).objectFit==='fill'||[b,a,skin]
            ""","拖拽舞台 · 头像、间距、底图与气泡的初始几何");

        async Task<double[]> Center(string selector)=>Decode<double[]>(await Js($$"""
            (()=>{const r=directProbe.rect({{Encode(selector)}});return [r.x+r.width/2,r.y+r.height/2,directProbe.unit()]})()
            """));
        Task Mouse(string type,double x,double y,int buttons=0)=>view.CoreWebView2.CallDevToolsProtocolMethodAsync(
            "Input.dispatchMouseEvent",Encode(new{type,x,y,button="left",buttons,clickCount=1}));
        async Task Drag(string selector,double dx,double dy)
        {
            var c=await Center(selector);
            double x=c[0],y=c[1],unit=c[2];
            await Mouse("mouseMoved",x,y);
            await Mouse("mousePressed",x,y,1);
            await Mouse("mouseMoved",x+dx*unit,y+dy*unit,1);
            await Mouse("mouseReleased",x+dx*unit,y+dy*unit);
        }
        async Task Wheel(string selector,bool alt=false)
        {
            var c=await Center(selector);
            await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",Encode(new{
                type="mouseWheel",x=c[0],y=c[1],deltaX=0,deltaY=-120,modifiers=alt?1:0
            }));
        }
        await Drag(".as-balloon",96,54);
        await check("""
            const {rect,unit,base,slider}=directProbe,b=rect('.as-balloon'),s=p.ancientScenes[0];
            return Math.abs((b.x-base[0])/unit()-96)<3&&Math.abs((b.y-base[1])/unit()-54)<3&&
             Math.abs(s.boxX-5)<.3&&Math.abs(s.boxY-5)<.3&&s.boxX===slider('BoxX')&&s.boxY===slider('BoxY')&&
             !$('.as-hud').hidden&&$('#ancientStudio').dataset.zoom==='false'||[b,base,s.boxX,s.boxY,uiErrors]
            ""","拖拽舞台 · 对话框主体平移，HUD 与双轴滑杆同步");
        await Drag("[data-handle=right]",100,0);
        await Drag("[data-handle=left]",-40,0);
        await Drag("[data-handle=bottom]",0,30);
        await check("""
            const {rect,unit,slider}=directProbe,b=rect('.as-balloon'),s=p.ancientScenes[0];
            directProbe.left=b.x;
            return Math.abs(s.boxWidth-820)<5&&Math.abs(s.boxHeight-106)<3&&
             s.boxWidth===slider('BoxWidth')&&s.boxHeight===slider('BoxHeight')&&
             Math.abs(b.width/unit()-s.boxWidth)<1&&Math.abs(b.height/unit()-s.boxHeight)<1||[b,s.boxWidth,s.boxHeight]
            ""","拖拽舞台 · 对话框左右及下缘手柄修改宽、高");
        await Drag(".as-avatar",42,-16);
        await check("""
            const {rect,slider}=directProbe,s=p.ancientScenes[0];
            return s.avatarGap<0&&s.avatarY<0&&s.avatarGap===slider('AvatarGap')&&s.avatarY===slider('AvatarY')&&
             Math.abs(rect('.as-balloon').x-directProbe.left)<1&&rect('.as-avatar').right>directProbe.left
            ""","拖拽舞台 · 头像上移并叠入左框，文字气泡保持原位");
        await Drag("[data-handle=avatar]",32,32);
        await Wheel(".as-avatar");
        await wait("Math.abs(p.ancientScenes[0].avatarSize-112)<3&&directProbe.slider('AvatarSize')===p.ancientScenes[0].avatarSize",
            "拖拽舞台 · 头像角标与滚轮缩放");
        await Drag(".as-banner",-390,-130);
        await Drag("[data-handle=title]",25,12);
        await check("""
            const {slider}=directProbe,s=p.ancientScenes[0];
            directProbe.scale=s.titleScale;
            return s.titleX<-19&&s.titleY<-11&&s.titleScale>100&&
             s.titleX===slider('TitleX')&&s.titleY===slider('TitleY')&&s.titleScale===slider('TitleScale')
            ""","拖拽舞台 · 标题横幅移位与角标缩放");
        await Wheel(".as-banner");
        await wait("directProbe.slider('TitleScale')===directProbe.scale+2","拖拽舞台 · 滚轮缩放标题");
        await Drag("#sceneHideTitle",0,0);
        await wait("!p.ancientScenes[0].showTitle&&$('.as-banner').hidden&&!$('#sceneShowTitle').checked","拖拽舞台 · × 一键隐藏标题");
        await Js("$('#sceneShowTitle').click()");
        await Wheel(".as-balloon");
        await wait("directProbe.slider('BoxScale')===102","拖拽舞台 · 滚轮缩放对话框");
        await Wheel(".as-balloon",true);
        await wait("directProbe.slider('FontSize')===25","拖拽舞台 · Alt + 滚轮调字号");
        await check("""
            const input=$('#sceneTextPadX');input.value=96;input.dispatchEvent(new Event('input'));
            input.dispatchEvent(new Event('change'));
            return p.ancientScenes[0].textPadX===96&&getComputedStyle($('.as-balloon')).paddingLeft==='96px'&&
             getComputedStyle($('#scenePreviewLine')).fontSize==='25px'&&!$('.as-banner').hidden
            ""","拖拽舞台 · 滑杆反向更新内边距，恢复标题");
        await wait("!dirty&&!live.uploading&&live.revision!==directProbe.revision&&!$('#toast').classList.contains('visible')",
            "拖拽舞台 · 防抖自动保存与新修订");
        await Js("""
            if(!$('#assistant').classList.contains('mini'))$('#taskFold').click();
            $('#ancientHall').scrollTop=0
            """);
        await wait("$('#assistant').classList.contains('mini')&&$('#hallPlay').getBoundingClientRect().top>=0",
            "拖拽舞台 · 展示先古工具栏、舞台及排版面板");
        await capture("layout-stage-direct-edit");
        await Js("directProbe.normal=directProbe.unit();$('.as-zoom').click()");
        await wait("""
            $('#ancientStudio').dataset.zoom==='true'&&directProbe.unit()>directProbe.normal&&
            Math.abs(directProbe.rect('.as-balloon').width/directProbe.unit()-p.ancientScenes[0].boxWidth*1.02)<1
            ""","拖拽舞台 · 独立放大按钮保持舞台像素比例");
        await Js("$('.as-zoom').click()");
        await wait("directProbe.unit()===directProbe.normal&&!dirty","拖拽舞台 · 还原不写入工程");
        await check("""
            const s=p.ancientScenes[0],skin=s.dialogueBox;
            $('#sceneNovel').click();
            if(!s.showAvatar||s.avatarSize!==128||s.avatarGap>=0||s.boxX!==0||s.boxY<=0)return 'novel';
            $('#sceneCompact').click();
            if(s.boxX||s.boxY||s.boxWidth>=680)return 'compact';
            $('#sceneNoTitle').click();
            if(s.showTitle||!$('.as-banner').hidden)return 'title';
            $('#sceneBoxReset').click();
            return s.showTitle&&s.titleY===0&&s.avatarSize===76&&s.avatarGap===12&&
             s.boxWidth===680&&s.boxHeight===76&&s.dialogueBox===skin&&$('#sceneBoxReset').disabled
            ""","拖拽舞台 · 预设、隐藏与重置，保留底图");
        await wait("!dirty&&!live.saving","拖拽舞台 · 预设自动保存");
        await Js("$('#taskFold').click()");
        await Js("delete window.directProbe");
    }
}
