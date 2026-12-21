using System.Text.Json;
using static Maker.Core.Workspace;
namespace Maker.Core;

static class ImageReviewTests
{
    static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}

    internal static void Run(TextWriter log)
    {
        var p=Defaults.Showcase();
        string line="本机正文。暮色缓缓降临，越过那道山脊之后，清泉旁还有一盏灯。🌌 期待下次相遇。";
        p.AncientScenes.Add(new(){Act=2,Dialogue=line+"\n第二句。",Portrait=Artwork.Relic});
        var profile=new AiProfile{Id="fixture",Model="offline"};
        var request=JsonSerializer.SerializeToElement(new{
            mode="review",images=Array.Empty<string>(),selected=Array.Empty<string>(),reference="",
            vision=new{act=2,png=Artwork.Relic,destination=Encode(ImageReview.Destination(profile))}
        });
        var client=new WorkspaceTests.Client();
        var v=ImageReview.Read(request,profile,client);
        try{ImageReview.Read(request,profile with{Model="other"},client);throw new Exception("accepted stale destination");}
        catch(ArgumentException){}
        var settings=new CodexSettings{InputImages=[Artwork.Relic,Artwork.Card]};
        Check(!Encode(settings).Contains(Artwork.Relic),"image persisted");
        var t=v.Result(p,Encode(new{reply="留出上缘",foreground="#222222",background="#181818",pageSize=24}));
        var after=StudioPatch.Apply(p,p,t.Edits,false);
        var scene=after.AncientScenes.Single();
        Check(scene.BoxColor=="#181818" && scene.TextColor=="#FFFFFF" && scene.Portrait==Artwork.Relic,"low contrast");
        Check(scene.Dialogue.Split('\n').Length>2 && scene.Dialogue.Replace("\n","")==line+"第二句。","pagination changed text");
        var delta=StudioPatch.Diff(p,after);
        var undo=StudioPatch.Inverse(p,after,delta);
        Check(Encode(StudioPatch.Apply(after,after,undo,true))==Encode(p),"undo");
        Check((v with{Act=0}).Result(p,Encode(new{reply="构图"})).Edits.Length==0,"analysis wrote edits");
        log.WriteLine("PASS image desk: legacy destination lock, contrast, text-preserving pagination, undo");
        foreach(string protocol in new[]{"openai-chat","openai-responses","anthropic","gemini"})
        {
            var provider=new HttpProvider(profile with{Protocol=protocol});
            var body=provider.Payload(settings,"question",0);
            var content=(protocol=="gemini"?body["contents"]![0]!["parts"]:
                body[protocol=="openai-responses"?"input":"messages"]![0]!["content"])!.AsArray();
            Check(content.Count==3 && content[0]!["text"]!.GetValue<string>()=="question","missing user text "+protocol);
            for(int i=0;i<settings.InputImages.Length;i++)
            {
                var image=content[i+1]!;
                string png=settings.InputImages[i],url="data:image/png;base64,"+png;
                bool valid=protocol switch{
                    "gemini"=>image["inlineData"]!["mimeType"]!.GetValue<string>()=="image/png"&&image["inlineData"]!["data"]!.GetValue<string>()==png,
                    "anthropic"=>image["type"]!.GetValue<string>()=="image"&&image["source"]!["type"]!.GetValue<string>()=="base64"&&
                        image["source"]!["media_type"]!.GetValue<string>()=="image/png"&&image["source"]!["data"]!.GetValue<string>()==png,
                    "openai-responses"=>image["type"]!.GetValue<string>()=="input_image"&&image["image_url"]!.GetValue<string>()==url,
                    _=>image["type"]!.GetValue<string>()=="image_url"&&image["image_url"]!["url"]!.GetValue<string>()==url
                };
                Check(valid,"missing or reordered attachment "+protocol);
            }
            Check(!provider.Payload(new(),"next",0).ToJsonString().Contains("iVBOR"),"previous turn image leaked");
        }
        string[] files=["one.png","two.png"];
        var args=CodexCli.Arguments(settings,"schema","reply",images:files);
        Check(args.Zip(args.Skip(1)).Where(a=>a.First=="-i").Select(a=>a.Second).SequenceEqual(files) &&
            !args.Contains("view_image") && args.Contains("read-only") && !args.Contains("danger-full-access"),"CLI multimodal input");
        Check(CodexCli.Arguments(new(),"schema","reply").Contains("view_image"),"CLI text request unexpectedly exposes images");
        log.WriteLine("PASS multimodal: 4 HTTP payloads and CLI -i ordering, view_image available, attachments never persisted or replayed");
        Edits(p,settings.InputImages,log);
    }

    static void Edits(Project p,string[] pictures,TextWriter log)
    {
        var card=new ItemRef("card","Beacon");
        var relic=new ItemRef("relic","Chime");
        var turn=new StudioTurn("","换上这张图并铺满","direct","card",card,[],true,"","running","",[]){ImageCount=1};
        p.Items.Single(i=>i.Id==card.Id).ArtFit=new("contain","top",80,5,8);
        Project Swap(StudioTurn input,string[] images)
        {
            var answer=ImageEdits.Direct(p,input,images)??throw new InvalidOperationException("未命中本地直换："+input.Text);
            Check(!Encode(answer).Contains("iVBOR"),"PNG leaked in direct answer");
            return StudioPatch.Apply(p,p,answer.Edits);
        }
        var direct=Swap(turn,[pictures[0]]); // Warm up serializers, GDI+ and regexes once.
        var item=direct.Items.Single(i=>i.Id==card.Id);
        Check(item.Png==pictures[0]&&item.ArtFit==new ArtFit(),"direct focus fit");
        var samples=new double[5];
        for(int n=0;n<samples.Length;n++)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var applied=Swap(turn,[pictures[0]]);
            timer.Stop();
            samples[n]=timer.Elapsed.TotalMilliseconds;
            Check(applied.Items.Single(i=>i.Id==card.Id).Png==pictures[0],"timed replacement missing");
        }
        Array.Sort(samples);
        double median=samples[2];
        Check(median<50,$"direct PNG assignment exceeded 50 ms: median {median:F1} ms");
        Check(Swap(turn with{Text="把第一章背景换成图1"},[pictures[1]]).AncientScenes.Single(s=>s.Act==1).Background==pictures[1],"direct chapter");
        var ordered=Swap(turn with{Text="给已选按顺序换上",Selected=[relic,card]},pictures.Reverse().ToArray());
        Check(ordered.Items.Single(i=>i.Id==card.Id).Png==pictures[0]&&ordered.Items.Single(i=>i.Id==relic.Id).Png==pictures[1],"selection order");
        var mixed=turn with{Text="根据这个图制作独立图标并替换第一章头像",Selected=[card]};
        Check(ImageEdits.Direct(p,mixed,[pictures[0]])==null,"creative request consumed by local path");
        var prompt=StudioPrompt.Compose(p,mixed,[turn with{Text="保留蓝色轮廓"}]);
        Check(prompt.Contains("全权工作模式")&&prompt.Contains("保留蓝色轮廓")&&prompt.Contains("@img1")&&prompt.Contains("Beacon")&&
            prompt.Contains("Ancient3_")&&!prompt.Contains("iVBOR")&&prompt.Contains("优先操作目标"),"multimodal context missing");
        Check(StudioPrompt.Compose(p,mixed with{StrictSelection=true},[]).Contains("严格仅改"),"strict selection guide");
        log.WriteLine($"PASS local image replacement: sample PNG validation + focus fit metadata + patch, warm median of 5 {median:F1} ms (<50 ms), ordered selection, chapter, multimodal routing");
        StudioEdit[] edits=[
            new("card","Incoming","$add",Encode(new{zh="暮光",cost=2,png="@img1"})),
            new("relic","Chime","png","@img2"),
            new("ancient","1","avatar",Encode("@img1")),
            new("project",p.Id,"ancientScenes.1.background",Encode("@img2")),
            new("character","Keeper","motion.images.portrait",Encode("@img1")),
            new("character","Keeper","motion.frames.idle",Encode(new[]{"@img2","@img1"}))];
        var resolved=ImageEdits.Resolve(p,edits,pictures);
        var changed=StudioPatch.Apply(p,p,resolved);
        var scene=changed.AncientScenes.Single(s=>s.Act==1);
        var keeper=changed.Items.Single(i=>i.Id=="Keeper").Motion!;
        Check(changed.Items.Single(i=>i.Id=="Incoming").Png==pictures[0]&&changed.Items.Single(i=>i.Id=="Chime").Png==pictures[1]&&
            scene.ShowAvatar&&scene.Avatar==pictures[0]&&scene.Background==pictures[1]&&keeper.Images["portrait"]==pictures[0]&&
            keeper.Frames["idle"].SequenceEqual(pictures.Reverse())&&!Encode(resolved).Contains("iVBOR"),"image resolution");
        var diff=StudioPatch.Diff(p,changed);
        Check(Encode(StudioPatch.Apply(p,p,diff))==Encode(changed),"media patch replay");
        Check(Encode(StudioPatch.Apply(changed,changed,StudioPatch.Inverse(p,changed,diff)))==Encode(p),"media patch undo");
        try{ImageEdits.Resolve(p,[new("card","Beacon","png","@img3")],pictures);throw new Exception("accepted missing image");}
        catch(InvalidDataException){}
        log.WriteLine("PASS @img references: new card, relic, two ancient slots, portrait and animation frames; media-safe replay and undo");
    }
}
