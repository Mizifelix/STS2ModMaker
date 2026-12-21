using System.Text.Json;
using System.Text.Json.Nodes;
using static Maker.Core.Workspace;

namespace Maker.Core;

// Only the PNG chosen for this turn. It is not a property of a project, profile or saved turn.
sealed record ImageReview(string Png,int Act,ICodexClient Client)
{
    internal static object Destination(AiProfile profile)=>new{
        profile.Id,profile.Name,profile.Model,profile.Protocol,endpoint=profile.Cli?"本机 Codex":profile.BaseUrl
    };

    internal static ImageReview Read(JsonElement request,AiProfile profile,ICodexClient client)
    {
        var input=request.GetProperty("vision");
        if(input.GetProperty("destination").GetString()!=Encode(Destination(profile)))
            throw new ArgumentException("模型方案已切换，请重新确认发图。");
        int act=input.GetProperty("act").GetInt32();
        if(act is <0 or >3)throw new ArgumentException("先古章节无效。");
        string png=input.GetProperty("png").GetString()!;
        ImageEdits.Validate([png]);
        return new(png,act,client);
    }

    internal StudioAnswer Result(Project project,string text)
    {
        using var doc=JsonDocument.Parse(text,new(){AllowDuplicateProperties=false});
        var root=doc.RootElement;
        string reply=root.GetProperty("reply").GetString()!;
        if(string.IsNullOrWhiteSpace(reply)||reply.Length>12000||reply.Contains("iVBORw0KGgo"))
            throw new InvalidDataException("看图回复为空、过长或包含图片数据。");
        if(Act==0)return new(reply,[]);
        var (bg,fg,adjusted)=Palette(root.GetProperty("background").GetString()!,root.GetProperty("foreground").GetString()!);
        int size=root.GetProperty("pageSize").GetInt32();
        if(size is <22 or >48)throw new InvalidDataException("每页字数应在 22 到 48 之间。");
        string id=Act.ToString();
        List<StudioEdit> edits=[new("ancient",id,"boxColor",Encode(bg)),new("ancient",id,"textColor",Encode(fg))];
        var scene=project.AncientScenes.SingleOrDefault(s=>s.Act==Act);
        string status="无需新增分页。";
        if(scene!=null)
        {
            string pages=Paginate(scene.Dialogue,size);
            if(pages.Length>500)status="分页后会超过 500 字，已保留原文，请手动分段。";
            else if(pages!=scene.Dialogue)
            {
                edits.Add(new("ancient",id,"dialogue",Encode(pages)));
                status="开场按画面留白分页，只插入换行；游戏中点继续翻页。";
            }
            if(scene.DialogueBox!=""||scene.BoxOpacity<100)status+=" 自定义底图或透明度会影响实际对比，请核对预览。";
        }
        return new($"第{Act}章 · 排版与配色预览 {bg} / {fg}"+(adjusted?"（已加强文字对比）":"")+
            $" · 每页约 {size} 字。"+status+"\n"+reply,edits.ToArray());
    }

    // The model chooses a density, never edits the wording. Split only between grapheme clusters.
    static string Paginate(string original,int size)
    {
        if(original.Contains('\r'))return original;
        var pages=new List<string>();
        foreach(string line in original.Split('\n'))
        {
            var starts=System.Globalization.StringInfo.ParseCombiningCharacters(line);
            int start=0;
            while(start<starts.Length)
            {
                int width=0,end=start,cut=start;
                while(end<starts.Length)
                {
                    char c=line[starts[end]];
                    int next=width+(c<128?1:2);
                    if(next>2*size)break;
                    width=next;
                    end++;
                    if(width>=size && "，。！？；、… ,.!?;".Contains(c))cut=end;
                }
                if(end==starts.Length)break;
                if(cut>start)end=cut;
                else if("，。？！；、）》」”".Contains(line[starts[end]]))end--;
                pages.Add(line[starts[start]..starts[end]]);
                start=end;
            }
            pages.Add(start==0?line:line[starts[start]..]);
        }
        return string.Join('\n',pages);
    }

    static (string Background,string Foreground,bool Adjusted) Palette(string bg,string fg)
    {
        static double Light(string c)
        {
            if(c.Length!=7||c[0]!='#'||c.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF")>=0)
                throw new InvalidDataException("配色必须为 #RRGGBB。");
            double Channel(int pos)
            {
                double v=Convert.ToByte(c.Substring(pos,2),16)/255d;
                return v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);
            }
            return .2126*Channel(1)+.7152*Channel(3)+.0722*Channel(5);
        }
        double a=Light(bg)+.05,b=Light(fg)+.05;
        if(Math.Max(a,b)/Math.Min(a,b)>=4.5)return (bg,fg,false);
        return (bg,a/.05>1.05/a?"#000000":"#FFFFFF",true);
    }

    internal static JsonArray Content(string protocol,string text,string[] pictures)
    {
        var content=new JsonArray(protocol=="gemini"?new JsonObject{["text"]=text}:
            new JsonObject{["type"]=protocol=="openai-responses"?"input_text":"text",["text"]=text});
        foreach(var png in pictures)
        {
            const string prefix="data:image/png;base64,";
            content.Add(protocol switch{
                "gemini"=>new JsonObject{["inlineData"]=new JsonObject{["mimeType"]="image/png",["data"]=png}},
                "openai-responses"=>new JsonObject{["type"]="input_image",["image_url"]=prefix+png},
                "openai-chat"=>new JsonObject{["type"]="image_url",["image_url"]=new JsonObject{["url"]=prefix+png}},
                "anthropic"=>new JsonObject{["type"]="image",["source"]=new JsonObject{["type"]="base64",["media_type"]="image/png",["data"]=png}},
                _=>throw new ArgumentException("此协议没有视觉输入通道。")
            });
        }
        return content;
    }
}
