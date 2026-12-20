using System.Text.Json;
using static Maker.Core.Workspace;
namespace Maker.Core;

static class ImageReviewTests
{
    static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}

    sealed class VisionClient:ICodexClient
    {
        public Task<CliStatus> Status(CodexSettings settings,CancellationToken token)=>throw new NotSupportedException();
        public Task<CodexReply> Ask(CodexSettings settings,string prompt,Action<string> activity,CancellationToken token)
        {
            Check(settings.Vision?.Png==Artwork.Relic && !prompt.Contains("本机正文") && !prompt.Contains(Artwork.Relic),"unexpected context");
            return Task.FromResult(new CodexReply(Encode(new{reply="留出上缘",foreground="#222222",background="#181818",pageSize=24}),null));
        }
    }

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
        var client=new VisionClient();
        var v=ImageReview.Read(request,profile,client);
        try{ImageReview.Read(request,profile with{Model="other"},client);throw new Exception("accepted stale destination");}
        catch(ArgumentException){}
        var settings=new CodexSettings{Vision=v};
        Check(!Encode(settings).Contains(Artwork.Relic),"image persisted");
        var t=v.Ask(p,settings,"配色",_=>{},CancellationToken.None).GetAwaiter().GetResult();
        var after=StudioPatch.Apply(p,p,t.Edits,false);
        var scene=after.AncientScenes.Single();
        Check(scene.BoxColor=="#181818" && scene.TextColor=="#FFFFFF" && scene.Portrait==Artwork.Relic,"low contrast");
        Check(scene.Dialogue.Split('\n').Length>2 && scene.Dialogue.Replace("\n","")==line+"第二句。","pagination changed text");
        var delta=StudioPatch.Diff(p,after);
        var undo=StudioPatch.Inverse(p,after,delta);
        Check(Encode(StudioPatch.Apply(after,after,undo,true))==Encode(p),"undo");
        Check((v with{Act=0}).Result(p,Encode(new{reply="构图"})).Edits.Length==0,"analysis wrote edits");
        foreach(string protocol in new[]{"openai-chat","openai-responses","anthropic","gemini"})
        {
            var content=v.Content(protocol,"question");
            Check(content.Count==2 && content[1]!.ToJsonString().Contains(Artwork.Relic[..18]),"missing image "+protocol);
        }
        var args=CodexCli.Arguments(settings,"schema","reply",image:"one.png");
        Check(args.Contains("--image") && args.Contains("one.png") && args.Contains("read-only") && !args.Contains("danger-full-access"),"CLI image isolation");
        log.WriteLine("PASS image desk: offline single image, destination lock, 4 protocols, CLI args, contrast, text-preserving pagination, undo");
    }
}
