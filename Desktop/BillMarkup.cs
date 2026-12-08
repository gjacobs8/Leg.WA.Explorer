using System.Net;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;

namespace WALeg.Desktop;

internal static class BillMarkup
{
    internal static string BillHtml(string source)
    {
        var document=new HtmlParser().ParseDocument(source);
        var output=new StringBuilder();
        void Render(INode node)
        {
            if(node is IText text){output.Append(WebUtility.HtmlEncode(text.Data));return;}
            if(node is not IElement element)return;
            var tag=element.LocalName;
            if(tag is "style" or "script" or "iframe" or "object")return;
            string style=(element.GetAttribute("style")??"").ToLowerInvariant();
            string wrapper=tag switch {
                "p" or "div" or "table" or "tr" or "td" or "th" or "b" or "strong" or "i" or "em" or "sup" or "sub" or "h1" or "h2" or "li" or "ul" or "ol"=>tag,
                _=>"span"};
            if(tag is "br" or "hr"){output.Append("<"+tag+">");return;}
            output.Append("<"+wrapper+">");
            bool add=tag is "ins" or "u" || style.Contains("underline");
            bool remove=tag is "del" or "strike" or "s" || style.Contains("line-through");
            bool bold=style.Replace(" ","").Contains("font-weight:bold");
            if(add)output.Append("<ins>");
            if(remove)output.Append("<del>");
            if(bold)output.Append("<b>");
            foreach(var child in element.ChildNodes)Render(child);
            if(bold)output.Append("</b>");
            if(remove)output.Append("</del>");
            if(add)output.Append("</ins>");
            output.Append("</"+wrapper+">");
        }
        if(document.Body!=null)foreach(var child in document.Body.ChildNodes)Render(child);
        return Page(output.ToString());
    }
    internal static string Changes(string oldText,string newText,string oldLabel,string newLabel)
    {
        var model=InlineDiffBuilder.Diff(oldText,newText);
        var html=new StringBuilder("<h3>"+WebUtility.HtmlEncode(oldLabel)+" &#8594; "+WebUtility.HtmlEncode(newLabel)+"</h3>");
        int count=0;
        foreach(var line in model.Lines)
        {
            if(line.Type is not (ChangeType.Inserted or ChangeType.Deleted))continue;
            string tag=line.Type==ChangeType.Inserted?"ins":"del";
            html.Append("<p><"+tag+">"+WebUtility.HtmlEncode(line.Text)+"</"+tag+"></p>");
            count++;
        }
        if(count==0)html.Append("<p>No text changes between these versions.</p>");
        return Page(html.ToString());
    }
    private static string Page(string body)=>"<html><head><meta charset='utf-8'><style>body{font:16px Georgia;line-height:1.5;margin:16px;color:#202526}div,p{margin:.45em 0}ins{background:#d8f2df;text-decoration:underline}del{background:#ffe3df;text-decoration:line-through}</style></head><body>"+body+"</body></html>";
}
