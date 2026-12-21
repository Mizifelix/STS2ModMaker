using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using static Maker.Core.Workspace;

namespace Maker.Core;

static partial class Smoke
{
    static async Task AutoFitUi(Form host,WebView2 view,TextWriter log,Func<string,string,Task> wait,Func<string,string,Task> check)
    {
        // A synthetic local project: one replacement with a different ID and no intangible effect.
        var p=Defaults.Sample();
        p.Id="AutoFitLab";
        p.Items.RemoveAll(i=>i.Kind is not ("card" or "relic"));
        var bell=p.Items.Single(i=>i.Id=="Chime");
        bell.Id="Ancient3_WindChime";bell.Zh="风铃";bell.Rarity="Ancient";
        bell.Desc="战斗开始时，获得 7 点格挡。";
        var card=p.Items[0];
        card.ArtFit=new("contain","top",90);
        p.AncientScenes.Add(new AncientScene{Act=3,Name="观星者",Subtitle="云海尽头的守望者",
            Background=Artwork.Card,BackgroundFit=new("contain","bottom"),Portrait=Artwork.Relic,Avatar=Artwork.Relic});
        await view.ExecuteScriptAsync("if(!$('#assistant').classList.contains('mini'))$('#taskFold').click();"+
            $"ancientHall.openAct(3);project({Encode(p)},false,'ancients');save(true)");
        const string hall="$('#ancientHall')?.dataset.ready==='true'&&!dirty&&!!live.revision";
        await wait(hall,"第三章独立适配样例保存");
        await check("""
            const rows=[...document.querySelectorAll('#hallGrid [data-hall-option]')];
            const bells=rows.filter(e=>e.querySelector('h3')?.textContent.trim()==='风铃');
            if(bells.length!==1||bells[0].dataset.hallOption!=='Ancient3_WindChime'||bells[0].dataset.installed!=='true'||
               bells[0].innerText.includes('无实体'))return rows.map(e=>e.innerText.slice(0,35));
            const remove=$('#hallGrid [data-installed=false] [data-hall-hide]');
            window.hiddenPreset=remove.dataset.hallHide;window.hallStamp=live.revision;remove.click();return true
            ""","界面只出现新版风铃，内置项可点删");
        await wait(hall+"""
             && !!$('#hallRestore')&&p.hiddenAncientTemplates.includes(hiddenPreset)&&live.revision!==hallStamp&&
             !document.querySelector('[data-hall-option="'+hiddenPreset+'"]')
            ""","隐藏模板已落盘并出现章节恢复入口");
        const string undo="document.dispatchEvent(new KeyboardEvent('keydown',{key:'z',ctrlKey:true,bubbles:true,cancelable:true}))";
        await view.ExecuteScriptAsync(undo);
        await wait(hall+"""
             && !p.hiddenAncientTemplates.includes(hiddenPreset)&&live.revision===hallStamp&&
             !!document.querySelector('[data-hall-option="'+hiddenPreset+'"]')
            ""","Ctrl+Z 恢复模板和工程原始哈希");
        await check("""
            const fields=[...document.querySelectorAll('#hallGrid [data-installed=false] input[data-pick]')].slice(0,2);
            fields.forEach(box=>box.click());if(chosen().length!==2)return false;
            $('#multiDelete').click();return true
            ""","两个模板可共同勾选删除");
        await wait(hall+"&&p.hiddenAncientTemplates.length===2&&!!$('#hallRestore')","批量移除本章模板");
        await view.ExecuteScriptAsync("$('#hallRestore').click()");
        await wait(hall+"&&!p.hiddenAncientTemplates.length&&live.revision===hallStamp","只恢复本章已隐藏模板");

        async Task Capture(string name)
        {
            await wait("!$('#toast').classList.contains('visible')","截图前等待提示退场");
            await Task.Delay(180);
            string path=Cache("layout-autofit-"+name+".png");
            await using(var file=File.Create(path))
                await view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
            PckArchive.CheckPng(File.ReadAllBytes(path));
            using var screenshot=new Bitmap(path);
            log.WriteLine($"PASS WebView2 {screenshot.Width}×{screenshot.Height} {path}");
        }

        await view.ExecuteScriptAsync("""
            window.measureFit=ancient=>{
             const area=$(ancient?'#scenePreview':'#stage .card'),region=$(ancient?'#ancientHall':'#stage'),
              bar=$(ancient?'#sceneFit':'#itemFit'),container=$(ancient?'.as-monitor':'.resultVisual');
             const b=area.getBoundingClientRect(),c=container.getBoundingClientRect(),r=region.getBoundingClientRect(),
                   w=innerWidth,h=innerHeight;
             const bad=['body','#workspace','#main',ancient?'#ancientHall':'.editorSplit',
               ancient?'#ancientStudio':'.preview',ancient?'.as-wrap':'#stage',ancient?'#sceneFit':'#itemFit']
               .filter(q=>$(q).scrollWidth>$(q).clientWidth+2);
             if(ancient){
               const mainWidth=$('#main').clientWidth;
               const cards=[...document.querySelectorAll('#hallGrid article')];
               const firstRow=cards.filter(el=>Math.abs(el.offsetTop-cards[0].offsetTop)<2).length;
               if(firstRow!==(mainWidth>920?3:mainWidth>590?2:1))bad.push('reward columns: '+firstRow);
               const tabs=[...document.querySelectorAll('.ah-acts [data-hall-act]')];
               if(tabs.length!==3||tabs.some(el=>el.offsetTop!==tabs[0].offsetTop))bad.push('chapter row');
               if($('#ancientStudio').clientWidth>740&&c.right>$('#sceneIdentityHost').getBoundingClientRect().left+1)
                 bad.push('stacked scene controls');
               for(const sel of ['#hallBody','#hallGrid','#sceneSlots','#sceneIdentityHost'])
                 if($(sel).scrollWidth>$(sel).clientWidth+2)bad.push(sel);
             }
             const cost=ancient?b:area.querySelector('.cost').getBoundingClientRect();
             const fraction=ancient?b.width/c.width:b.height/Math.min(c.height,c.width*332/218);
             return {w,h,header:[$('header').scrollWidth,$('#top').clientWidth,$('#top').scrollWidth],scroll:region.scrollTop,width:Math.round(b.width),height:Math.round(b.height),region:Math.round(r.height),
              container:[c.width,c.height],screen:[b.x,b.y,b.right,b.bottom],fraction:+fraction.toFixed(3),aspect:+(b.width/b.height).toFixed(3),bad,
              within:cost.top>=r.top-1&&cost.left>=r.left-1&&b.left>=-2&&b.right<=w+2&&b.top>=-2&&b.bottom<=h+2&&b.left>=r.left-2&&b.right<=r.right+2&&b.top>=r.top-2&&b.bottom<=r.bottom+2,
              controls:[...bar.querySelectorAll('.fitLine>*')].every(e=>e.getBoundingClientRect().right<=bar.getBoundingClientRect().right+2)}
            }
            """);
        foreach(bool ancient in new[]{true,false})
        {
            string title=ancient?"先古":"卡牌",bar=ancient?"#sceneFit":"#itemFit";
            if(!ancient)await view.ExecuteScriptAsync("go('card',0)");
            await wait($"$('{bar}')?.dataset.status==='ready'&&$('{bar} [data-fit-mode]').value==='contain'",title+"读取原有完整模式");
            await view.ExecuteScriptAsync($"window.lastFitHash=live.revision;$('{bar} [data-auto-fit]').click()");
            string target=ancient?"p.ancientScenes[0].backgroundFit":"p.items[0].artFit";
            string image=ancient?"#sceneBackgroundImg":"#stage .card .art img";
            await wait($"!dirty&&live.revision!==lastFitHash&&{target}.mode==='cover'&&{target}.focus==='center'&&"+
                $"$('{bar} output').innerText==='✓ 已适配填满'&&$('{image}')?.naturalWidth==={(ancient?1920:500)}",title+"一键按导出画幅铺满、确认、落盘");
            foreach(var (width,height) in new[]{(1280,720),(1440,900),(1920,1080),(2560,1440)})
            {
                host.ClientSize=new Size(width,height);
                await Task.Delay(140);
                foreach(bool expanded in new[]{true,false})
                {
                    string name=$"{title} {width}×{height} 助手"+(expanded?"展开":"收起");
                    await view.ExecuteScriptAsync("$('#taskFold').click()");
                    await Task.Delay(180);
                    string expr=ancient?"true":"false";
                    await Task.Delay(60);
                    log.WriteLine(name+" "+await view.ExecuteScriptAsync($"measureFit({expr})"));
                    await check($$"""
                        const a=measureFit({{expr}});
                        return $('#assistant').classList.contains('mini')!=={{(expanded?"true":"false")}} &&
                          a.bad.length===0&&a.controls&&a.within&&a.fraction>={{(ancient?"0.96":"0.85")}}&&
                          Math.abs(a.aspect-{{(ancient?"16/9":"218/332")}})<0.025 || a
                        """,name+" 画幅比例、可用区占比、控件与横向边界");
                }
                if(width==1920)
                {
                    await Capture(ancient?"ancient":"card");
                    if(ancient)
                    {
                        await view.ExecuteScriptAsync("$('#sceneToggle').click();$('#ancientHall').scrollTop=0");
                        await wait("$('#sceneTools').hidden && $('#hallGrid article').offsetWidth>120","只看奖励模式");
                        await Capture("rewards");
                        await view.ExecuteScriptAsync("$('#sceneToggle').click()");
                        await wait("!$('#sceneTools').hidden","返回编辑场景");
                    }
                }
            }
            if(ancient)await check("""
                const beforeTrial=live.revision;
                $('#hallDraw').click();
                const choices=[...document.querySelectorAll('#hallTrial article')];
                if(choices.length!==3||$('#hallStudio').offsetHeight!==0)return 'trial visibility';
                if($('#main').clientWidth>920&&choices.some(el=>el.offsetTop!==choices[0].offsetTop))return 'trial columns';
                $('#hallBack').click();
                if(!$('#scenePreview').offsetWidth)return 'preview not restored';
                $('#hallOriginals').click();
                const fullWidth=$('#hallBody').clientWidth>=$('#ancientHall .ah-hero').clientWidth-2;
                $('#hallDesigns').click();
                return fullWidth&&!!$('#hallGrid')&&live.revision===beforeTrial
                ""","试抽三选一横向直达、返回场景、原版对照全宽");
        }

        await view.ExecuteScriptAsync("""
            window.framedHash=live.revision;
            updateBatch([p.items[0]],true);
            $('#taskFold').click();
            composeTest('把先古背景和这些卡牌图片完整保留')
            """);
        await wait("""
            !!$('#taskFlow [data-undo]')&&!taskDesk.committing&&p.items[0].artFit.mode==='contain'&&
            p.ancientScenes[0].backgroundFit.mode==='contain'&&$('#itemFit output')?.innerText==='✓ 已完整适配'
            ""","助手同时修改所选卡牌与明确指定的先古背景并刷新预览");
        await view.ExecuteScriptAsync("$('#taskFlow [data-undo]').click()");
        await wait("!taskDesk.committing&&live.revision===framedHash&&$('#itemFit output')?.innerText==='✓ 已适配填满'",
            "助手撤销画幅修改并还原工程哈希");
        await view.ExecuteScriptAsync("""
            updateBatch([p.items[0]],false);
            composeTest('用新版风铃替换第三层先古中原来带无实体效果的旧风铃，最终只保留一个风铃')
            """);
        await wait("""
            !!$('#taskFlow [data-undo]')&&!taskDesk.committing&&
            p.hiddenAncientTemplates.length===1&&db.ancientTemplates.some(t=>t.zh==='风铃'&&t.id===p.hiddenAncientTemplates[0])&&
            p.items.filter(i=>i.zh==='风铃').length===1&&p.items.some(i=>i.id==='Ancient3_WindChime'&&!i.desc.includes('无实体'))
            ""","助手用新版风铃替换旧模板，仅隐藏旧 ID");
        await view.ExecuteScriptAsync("$('#taskFold').click();go('cardShelf')");
        await wait("$('#galleryDetail .fitBar')?.dataset.status==='ready'&&$('#galleryGrid img[data-fitted]')?.naturalWidth===500",
            "图鉴缩略图与详情页使用卡牌导出画幅");
        foreach(var (width,height) in new[]{(1280,720),(1440,900),(1920,1080),(2560,1440)})
        {
            host.ClientSize=new Size(width,height);
            await Task.Delay(220);
            await check("""
                const bad=['body','#workGallery','#galleryGrid','#galleryDetail'].filter(q=>$(q).scrollWidth>$(q).clientWidth+2);
                return !bad.length||bad
                """,$"卡牌图鉴 {width}×{height} 网格与详情无横向溢出");
        }
    }
}
