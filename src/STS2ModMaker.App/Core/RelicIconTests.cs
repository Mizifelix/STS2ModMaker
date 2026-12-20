using static Maker.Core.Workspace;

namespace Maker.Core;

static class RelicIconTests
{
    internal static void Run(Project template)
    {
        static void Check(bool ok,string what)
        {
            if(!ok)throw new InvalidOperationException("遗物图标自检失败："+what);
        }
        var p=Decode<Project>(Encode(template));
        var first=p.Items.First(i=>i.Kind=="relic");
        var second=p.Items.Where(i=>i.Kind=="relic").Skip(1).First();
        first.Png=Artwork.Relic;
        ItemRef focus=new("relic",first.Id),other=new("relic",second.Id);
        const string request="把27个先古遗物图标重做，不要改机制";
        IconPlan? Plan(string text,params ItemRef[] selected)=>RelicIcons.Plan(p,text,focus,selected,false,new AiProfile());
        var batch=Plan(request)!;
        Check(batch.Items.Length==27 && batch.Items.All(i=>i.Kind=="relic"),"聚焦不等于限定");
        Check(Plan(request,other)!.Items.Single()==second && Plan("第二章所有遗物生成图标")!.Items.Length==9,"所选与章节");
        Check(Plan("如何重做图标？")==null && Plan("改名称，不要换图标")==null &&
            Plan("全部卡牌图标重做") is {Media.Length:>0} cards && cards.Media.All(m=>m.Kind=="card") && Plan("把剧情改成：为所有遗物生成图标")==null,"非执行语境");
        var turn=new StudioTurn("",request,"review","relic",focus,[],false,"","running","",[]);
        var prompt=StudioPrompt.Compose(p,turn,[]);
        Check(batch.Items.All(i=>prompt.Contains(i.Id)) && !prompt.Contains("iVBOR"),"图标上下文");
        var original=Encode(p);
        var game=new GameDecompiler(new ChildRunner(CancellationToken.None));
        var edits=RelicIcons.Resolve(p,turn with{Text="复制遗物图标"},[new("relic",second.Id,"png",Encode("@"+first.Id))],game);
        var updated=StudioPatch.Apply(p,p,edits,false);
        Check(updated.Items.Single(i=>i.Id==second.Id).Png==first.Png && !Encode(edits).Contains("iVBOR"),"本地引用");
        var undo=StudioPatch.Inverse(p,updated,StudioPatch.Diff(p,updated));
        Check(Encode(StudioPatch.Apply(updated,updated,undo,false))==original,"撤销");
        first.Png=RelicIcons.Normalize(Artwork.Card);
        Check(Plan(request)!.Ticket!=batch.Ticket,"旧确认失效");
        var bytes=Convert.FromBase64String(first.Png);
        Check(System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16))==256 &&
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20))==256,"256px");
    }
}
