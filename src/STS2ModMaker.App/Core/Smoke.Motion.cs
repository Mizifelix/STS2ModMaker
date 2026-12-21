using static Maker.Core.Workspace;
namespace Maker.Core;
static partial class Smoke
{
    // Synthetic transparent test frames; no art taken from the game or workshop.
    static byte[] KeeperFrame(int n)
    {
        using var bmp=new Bitmap(320,360);
        using var g=Graphics.FromImage(bmp);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var ink=new SolidBrush(Color.FromArgb(21,25,48));
        using var teal=new SolidBrush(Color.FromArgb(33,119,130));
        using var mint=new SolidBrush(Color.FromArgb(105,225,199));
        using var rim=new Pen(Color.FromArgb(244,197,117),4);
        using var halo=new Pen(Color.FromArgb(125,136,225,215),2);
        g.DrawEllipse(halo,59,21,162,162);g.DrawEllipse(halo,64,26,152,152);
        for(int k=0;k<9;k++){
            double a=Math.PI*(k+1)/5;
            g.FillEllipse(Brushes.Wheat,137+(int)(94*Math.Cos(a)),99-(int)(94*Math.Sin(a)),6,6);
        }
        int shift=n*6;
        void Shape(Brush fill,params Point[] path){g.FillPolygon(fill,path);g.DrawPolygon(rim,path);}
        Shape(ink,new(84,118),new(200,129),new(243,309),new(170,287),new(104,339),new(31,317+shift),new(69,229));
        Shape(teal,new(136,151),new(171,136),new(209,263),new(172,319),new(122,309),new(91,269));
        Shape(ink,new(106,28),new(159,54),new(188,95),new(199,142),new(137,173),new(83,132),new(95,72));
        Shape(teal,new(106,28),new(159,54),new(188,95),new(159,78),new(112,105),new(101,145),new(82,125),new(95,72));
        g.FillEllipse(mint,135,108,9,17);g.FillEllipse(mint,166,103,8,15);
        Shape(teal,new(77,128),new(135,154),new(200,128),new(182,166),new(136,180),new(96,160),new(48,191+shift),new(22,182+shift));
        Shape(ink,new(144,173),new(164,186),new(144,211),new(124,186));
        g.FillEllipse(mint,138,181,12,12);
        g.DrawLine(rim,259+shift,92,225,330);
        g.DrawEllipse(rim,228+shift,32,66,86);
        Shape(mint,new(260+shift,44),new(281+shift,77),new(260+shift,102),new(241+shift,77));
        g.FillEllipse(Brushes.White,255+shift,65,10,20);
        Shape(teal,new(183,163),new(240,193),new(235,229),new(195,222));
        g.FillEllipse(ink,230,193,27,30);g.DrawEllipse(rim,230,193,27,30);
        using var stream=new MemoryStream();
        bmp.Save(stream,System.Drawing.Imaging.ImageFormat.Png);return stream.ToArray();
    }

    static async Task MotionChecks(GameDecompiler g,ModBuilder builder,Func<string,object,Task<string>> api)
    {
        var p=Defaults.Showcase();p.Id="MotionStudio";
        var hero=p.Items.Single(i=>i.Kind=="character");
        var input=new{projectId=p.Id,hero=hero.Id};
        string folder=Decode<string>(await api("motionInit",new{input.projectId,input.hero,motion=new CharacterMotion()}));
        Test(folder==Cache("checks","projects","MotionStudio_assets","characters","Keeper") &&
            CharacterAssets.Actions.Values.All(k=>Directory.Exists(Path.Combine(folder,"动画帧",k)))&&
            Directory.Exists(Path.Combine(folder,"骨骼动画"))&& File.Exists(Path.Combine(folder,"角色配置.json"))&&File.Exists(Path.Combine(folder,"放图说明.txt")),"独立角色素材目录与中文配置");
        byte[] a=KeeperFrame(0),b=KeeperFrame(1);
        var data=new CharacterMotion();
        data.Fps["idle"]=5;
        data.Frames["idle"]=[Convert.ToBase64String(a),Convert.ToBase64String(b)];
        await api("motionSave",new{input.projectId,input.hero,slot="idle",motion=data});
        foreach(var dir in CharacterAssets.Actions.Values.Where(x=>x!="待机"))
        {
            File.WriteAllBytes(Path.Combine(folder,"动画帧",dir,"10.png"),a);
            File.WriteAllBytes(Path.Combine(folder,"动画帧",dir,"2.png"),b);
        }
        foreach(var (key,part) in CharacterAssets.Parts)
            File.WriteAllBytes(Path.Combine(folder,"立绘与界面",part+".png"),key=="energy"?Convert.FromBase64String(Artwork.Relic):a);
        hero.Motion=Decode<CharacterMotion>(await api("motionRead",input));
        Test(hero.Motion.Frames["attack"][0]==Convert.ToBase64String(b)&&hero.Motion.Fps["idle"]==5&&hero.Motion.Images.Count==4,"角色帧上传、自然排序、文件夹双向同步");
        p.Items.Single(i=>i.Kind=="relic").Hook="AfterDamageReceived";
        await api("save",new{project=p});
        string prompt=CodexPrompt.Compose(g,p,new("character",hero.Id),new Chat(),"加强角色",false,http:true);
        Test(!prompt.Contains("iVBOR")&&prompt.Contains("CharacterModel")&&!prompt.Contains("PotionModel")&&!prompt.Contains("Scenes:"),"角色裁剪无素材泄漏");
        string lite=CodexPrompt.Compose(g,Defaults.Sample(),null,new Chat(),"新增一张攻击牌",false);
        var whole=CodexContract.Schema();var single=CodexContract.Schema(["card"]);
        Test(single.Length<whole.Length/2&&single.Contains("upgradedCost")&&!single.Contains("upsertEvents"),
              $"领域契约 {whole.Length} → {single.Length} 字符");
        Test(lite.Contains("\"catalog\":") && lite.Contains("\"pages\":") && lite.Contains("upgradedCost")&&!lite.Contains("EventOption")&&!lite.Contains("PotionModel"),"全目录与单卡 API 按需注入 "+lite.Length+" 字符");
        Item Patch(string fields,string? request=null)=>CodexContract.Apply(p,"{\"reply\":\"已改\",\"upsertCards\":[{\"id\":\"Beacon\","+fields+"}]}",g,false,request:request).Project.Items[0];
        Test(Patch("\"cost\":1,\"upgradedCost\":1").CostUp==0&&Patch("\"cost\":3,\"upgradedCost\":2").CostUp==-1 &&
            Patch("\"costUp\":1","1费升级不变").CostUp==0&&Patch("\"desc\":\"造成99点伤害。\"").Desc.Contains("{Damage:diff()}"),"费用目标换算与中文插值预检");
        bool conflict=false;
        try{Patch("\"cost\":1,\"upgradedCost\":1,\"costUp\":1");}
        catch(Exception err) when(err.Message.Contains("增量矛盾")){conflict=true;}
        Test(conflict,"拒绝矛盾升级费用");
        var work=Cache("checks","generated",p.Id);
        File.Delete(Path.Combine(Directory.CreateDirectory(Path.Combine(work,"obj")).FullName,"restore.sha"));
        File.Delete(Path.Combine(work,"obj","pack.sha"));
        File.Delete(Path.Combine(work,p.Id+"_Keeper.cs"));
        var eventEdit=CodexContract.Apply(p,"""{"reply":"开场","upsertEvents":[{"id":"OldPier","pages":[{"text":"迷雾","english":"Mist","choices":[]}]}]}""",g,false);
        Test(eventEdit.Project.Items.Single(x=>x.Id=="OldPier").Pages[0].Choices.Single().Next==-1,"空开场补离开出口");
        var first=await builder.Build(p,true);
        Note(first.Log);
        var again=await builder.Build(p,true);
        Note(again.Log);
        Note($"BENCH 首次构建 {first.Milliseconds} ms / 二次增量 {again.Milliseconds} ms");
        Test(!first.Log.Contains("--no-restore")&&again.Log.Contains("--no-restore")&&again.Log.Contains("新编码 0")&&again.Log.Contains("复用已校验资源包")&&
            first.Files.SequenceEqual(again.Files)&&again.Files.Count==3&&new[]{first,again}.All(r=>r.Log.Contains("0 Warning(s)")&&r.Log.Contains("0 Error(s)")),"增量免还原、纹理命中与三件套哈希一致");
        var pack=new PckArchive(Path.Combine(again.Folder,p.Id+".pck"));
        string prefix=p.Id+"/characters/Keeper/";
        Test(again.Types.Contains(p.Id+"_KeeperMotion")&&again.Types.Contains(p.Id+"_Keeper")&&
            pack.Read(prefix+"idle/001.png").SequenceEqual(a)&&pack.Read(prefix+"attack/001.png").SequenceEqual(b)&&
            CharacterAssets.Parts.Keys.All(k=>pack.Read(prefix+k+".ctex").AsSpan().StartsWith("GST2"u8))&&
            CharacterAssets.Actions.Keys.All(k=>pack.Read(prefix+k+"/002.ctex").AsSpan().StartsWith("GST2"u8)),"角色模型、动作控制器与多帧资源包回读");
    }
}
