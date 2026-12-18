using System.Text.Json;
using static Maker.Core.StudioPatch;
using static Maker.Core.Workspace;

namespace Maker.Core;

static class StudioPatchTests
{
    public static void Run()
    {
        static void Require(bool ok,string step)
        {
            if(!ok)throw new InvalidOperationException("工作台补丁自检失败："+step);
        }
        var p=new Project {
            Items=[
                new(){Kind="card",Id="Arc",Zh="星芒",Png="AA=="},
                new(){Kind="character",Id="Hero",Motion=new(){Frames=new(){["idle"]=["AQ=="]}}},
                new(){Kind="relic",Id="Wind"}
            ],
            Framework=new(){["Library"]="class Library {}",["Rules"]="class Rules {}"}
        };
        var cost=new StudioEdit("card","Arc","cost","2");
        var name=new StudioEdit("card","Arc","zh",Encode("新星"));
        var first=Apply(p,p,[cost],false);
        var both=Apply(p,first,[name],false);
        var undone=Apply(first,both,Inverse(p,first,[cost]),true);
        Require(first.Items[0].Zh=="星芒" && both.Items[0].Cost==2 && both.Items[0].Zh=="新星" &&
            undone.Items[0].Cost==1 && undone.Items[0].Zh=="新星" && undone.Items[0].Png=="AA==","字段合并与独立撤销");

        StudioEdit[] edits=[
            new("project","","author",Encode("测试")),
            new("power","Glow","$add","""{"zh":"光"}"""),
            new("potion","Dew","$add","""{"zh":"露","effects":[{"op":"draw","amount":2}]}"""),
            new("card","Arc","customPower","""{"zh":"灼印"}"""),
            new("framework","Rules","code",Encode("class Rules { const int N = 2; }")),
            new("framework","Library","$delete","null"),
            new("framework","Helpers","code",Encode("class Helpers {}")),
            new("character","Hero","$delete","null")
        ];
        var next=Apply(p,p,edits,true);
        var diff=Diff(p,next);
        Require(diff.Length==edits.Length && Encode(Apply(p,p,diff,true))==Encode(next),"增删、框架和字段重放");
        Require(!Encode(diff).Contains("AQ==") && !Encode(diff).Contains("AA=="),"差异不得包含图片");
        Require(Encode(Apply(next,next,Inverse(p,next,diff),true))==Encode(p),"撤销恢复原位、图片、动画和框架");

        void Reject(Project live,StudioEdit edit,bool conflict=false,bool allowDelete=false)
        {
            try {Apply(p,live,[edit],allowDelete);}
            catch(InvalidOperationException e) when(conflict && e.Message.Contains("冲突")) {return;}
            catch(Exception e) when(!conflict && e is ArgumentException or JsonException) {return;}
            throw new InvalidOperationException("未阻止无效变更："+edit.Kind+"/"+edit.Id+"."+edit.Field);
        }
        Reject(first,cost with{Value="3"},true);
        Reject(first,new("card","Arc","$delete","null"),true,true);
        Reject(next,new("framework","Rules","code",Encode("")),true);
        Reject(p,new("project","","id",Encode("Other")));
        Reject(p,new("project","","items","[]"));
        Reject(p,new("card","Arc","$delete","null"));
        Reject(p,new("framework","Rules","$delete","null"));
        Reject(p,new("card","Arc","kind",Encode("relic")));
        Reject(p,new("card","Arc","png",Encode("")));
        Reject(p,new("character","Hero","motion","{}"));
        Reject(p,new("card","B","$add","""{"customIconBase64":"AA=="}"""));
        Reject(p,new("card","B","$add","""{"kind":"relic"}"""));
        Reject(p,new("card","Arc","effects","""[{"typo":1}]"""));
        Reject(p,new("card","Arc","effects","""[{"amount":1,"amount":2}]"""));
        Reject(p,new("card","Arc","cost",Encode("3")));
        Reject(p,new("card","Arc","zh","null"));
        Reject(p,new("card","Arc","effects","[null]"));
        Reject(p,new("framework","../A","code",Encode("")));
    }
}
