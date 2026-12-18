using System.Reflection;
using System.Text.RegularExpressions;
using static Maker.Core.Workspace;

namespace Maker.Core;

sealed partial class GameDecompiler
{
    record Signature(string Owner,string Name,string Text,bool Overridable);
    Lazy<Signature[]> signatures=null!;

    // MetadataLoadContext reads CLI metadata only. Never run module initializers, game code or a generated mod.
    static MetadataLoadContext Metadata()=>new(new PathAssemblyResolver(Directory.EnumerateFiles(Data,"*.dll")),"System.Private.CoreLib");
    static string CsType(Type type)
    {
        if(type.IsByRef)return "ref "+CsType(type.GetElementType()!);
        if(type.IsArray)return CsType(type.GetElementType()!)+"[]";
        if(type.IsGenericType)
        {
            var args=string.Join(", ",type.GenericTypeArguments.Select(CsType));
            return type.Name=="Nullable`1"?args+"?":type.Name.Split('`')[0]+"<"+args+">";
        }
        return type.FullName switch {
            "System.Void"=>"void","System.Boolean"=>"bool","System.String"=>"string","System.Decimal"=>"decimal",
            "System.Int32"=>"int","System.Single"=>"float","System.Object"=>"object",_=>type.Name};
    }
    static string Parameter(ParameterInfo p)
    {
        string type=CsType(p.ParameterType);
        var attr=p.GetCustomAttributesData().FirstOrDefault(a=>a.AttributeType.Name=="NullableAttribute");
        if(attr?.ConstructorArguments[0].Value is byte flag && flag==2)type+="?";
        string suffix=!p.IsOptional?"":" = "+(p.RawDefaultValue switch{null=>"null",bool b=>b?"true":"false",var v=>v.ToString()});
        return type+" "+p.Name+suffix;
    }

    Signature[] ReadSignatures()
    {
        using var reader=Metadata();
        var game=reader.LoadFromAssemblyPath(Dll);
        var results=new List<Signature>();
        var wanted=Models.Where(m=>m.Name is "AbstractModel" or "PowerModel" or "CardModel" or "RelicModel" or "MonsterModel" or "EventModel" or
            "EncounterModel" or "CharacterModel" or "PotionModel" or "CardPoolModel" or "RelicPoolModel" or "PotionPoolModel" or "Creature" or "Player" or "CardPlay" or "CombatHistory" or "DamageReceivedEntry" or "DamageResult" or
            "ICombatState" or "CombatState" or "ModelDb" or "AttackCommand" || m.Name.EndsWith("Cmd",StringComparison.Ordinal) && m.Full.Contains(".Commands."));
        foreach(var model in wanted)
        {
            var type=game.GetType(model.Full,true)!;
            foreach(var method in type.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly))
            {
                if(!method.IsPublic && !method.IsFamily && !method.IsFamilyOrAssembly)continue;
                bool prop=method.Name.StartsWith("get_",StringComparison.Ordinal);
                if(method.IsSpecialName&&!prop)continue;
                string name=prop?method.Name[4..]:method.Name;
                bool hook=method.IsVirtual&&!method.IsFinal;
                string prefix=(method.IsPublic?"public ":"protected ")+(method.IsStatic?"static ":hook?"virtual ":"");
                string generic=method.IsGenericMethod?"<"+string.Join(", ",method.GetGenericArguments().Select(t=>t.Name))+">":"";
                string args=prop?" { get; }":"("+string.Join(", ",method.GetParameters().Select(Parameter))+")";
                results.Add(new(model.Name,name,$"{model.Name}: {prefix}{CsType(method.ReturnType)} {name}{generic}{args}",hook));
            }
        }
        return results.ToArray();
    }

    static int Distance(string a,string b)
    {
        var row=Enumerable.Range(0,b.Length+1).ToArray();
        foreach(char c in a)
        {
            int last=row[0]++;
            for(int n=1;n<row.Length;n++)
            {
                int prev=row[n];
                row[n]=Math.Min(Math.Min(prev,row[n-1])+1,last+(c==b[n-1]?0:1));
                last=prev;
            }
        }
        return row[^1];
    }

    public string[] SignatureHints(string diagnostic,string line,string before)
    {
        if(!Regex.IsMatch(diagnostic,@"\bCS(0115|0117|1061|1501|7036|1503)\b"))return [];
        var quoted=Regex.Matches(diagnostic,@"'([^']+)'").Select(m=>m.Groups[1].Value).ToArray();
        bool hook=diagnostic.Contains("CS0115:");
        string owner="",member="";
        if(hook)
        {
            var classes=Regex.Matches(before,@"\bclass\s+\w+\s*:\s*(?:[\w:]+\.)*(\w+Model)\b");
            if(classes.Count>0)owner=classes[^1].Groups[1].Value;
            if(quoted.Length>0)member=quoted[0].Split('(')[0].Split('.').Last();
        }
        else if(quoted.Length>=2 && (diagnostic.Contains("CS0117:")||diagnostic.Contains("CS1061:")))
        {
            owner=quoted[0].Split('.').Last().TrimEnd('?');
            member=quoted[1];
        }
        else
        {
            var calls=Regex.Matches(line,@"\b(\w+)\.(\w+)(?:<[^()]*?>)?\s*\(");
            var call=calls.FirstOrDefault(m=>quoted.Contains(m.Groups[2].Value))??calls.FirstOrDefault();
            if(call!=null){owner=call.Groups[1].Value;member=call.Groups[2].Value;}
            if(diagnostic.Contains("CS1501:")&&quoted.Length>0)member=quoted[0];
            if(diagnostic.Contains("CS7036:")&&quoted.Length>1)
            {
                string[] path=quoted[^1].Split('(')[0].Split('.');
                member=path[^1].Split('<')[0];
                if(path.Length>1)owner=path[^2];
            }
        }
        if(member.Length is 0 or >100)return [];
        var all=signatures.Value;
        bool known=all.Any(m=>m.Owner==owner);
        var options=all.Where(m=>(!hook||m.Overridable) && (!known || m.Owner==owner ||
            (owner.EndsWith("Model",StringComparison.Ordinal)&&m.Owner=="AbstractModel")));
        var matches=options.Where(m=>m.Name==member).ToArray();
        if(matches.Length==0)
            matches=options.OrderBy(m=>Distance(m.Name,member)).ThenBy(m=>m.Name.Length).Take(4).ToArray();
        return matches.OrderByDescending(m=>line.Contains(m.Owner+".",StringComparison.Ordinal)).Take(12).Select(m=>m.Text).ToArray();
    }

    public static string[] DiscoverModels(string file)
    {
        using var reader=Metadata();
        var parent=reader.LoadFromAssemblyPath(Dll).GetType("MegaCrit.Sts2.Core.Models.AbstractModel",true)!;
        return reader.LoadFromAssemblyPath(file).GetExportedTypes()
            .Where(t=>!t.IsNested && !t.IsAbstract && t.IsSubclassOf(parent) && t.GetConstructor(Type.EmptyTypes)!=null)
            .Select(t=>t.Name+":"+t.BaseType!.Name).ToArray();
    }
}
