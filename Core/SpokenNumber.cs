using System.Globalization;
using System.Text.RegularExpressions;

namespace OyeClicky;

public static class SpokenNumber
{
    static readonly string[] Small = ["zero","one","two","three","four","five","six","seven","eight","nine",
        "ten","eleven","twelve","thirteen","fourteen","fifteen","sixteen","seventeen","eighteen","nineteen"];
    static readonly string[] Tens = ["","","twenty","thirty","forty","fifty","sixty","seventy","eighty","ninety"];

    public static bool TryParse(string value,out long number)
    {
        number=0;
        value=value.Trim().ToLowerInvariant();
        if(Regex.IsMatch(value,@"^[0-9]{1,8}$|^[0-9]{1,3}(?:,[0-9]{2})*,[0-9]{3}$|^[0-9]{1,3}(?:,[0-9]{3})+$"))
            return long.TryParse(value.Replace(",",""),NumberStyles.None,CultureInfo.InvariantCulture,out number)
                && number<100_000_000;
        var words=value.Split([' ','-'],StringSplitOptions.RemoveEmptyEntries);
        if(words.Length==0) return false;
        var segment=new List<string>();
        int lastScale=int.MaxValue;
        foreach(string word in words) {
            int scale=word switch {"crore"=>10_000_000,"lakh" or "lac"=>100_000,"thousand"=>1_000,_=>0};
            if(scale==0) {
                if(word=="and" && segment.Count==0 && number>0) continue;
                segment.Add(word);
                continue;
            }
            if(scale>=lastScale || !Group(segment,out int subtotal) || subtotal==0) return false;
            number+=subtotal*(long)scale;
            lastScale=scale;
            segment.Clear();
        }
        if(segment.Count>0) {
            if(!Group(segment,out int rest)) return false;
            number+=rest;
        }
        return number<100_000_000;
    }

    static bool Group(List<string> words,out int number)
    {
        number=0;
        int at=0;
        if(words.Count>=2 && words[1]=="hundred") {
            int hundred=Array.IndexOf(Small,words[0]);
            if(hundred is <1 or >9) return false;
            number=hundred*100;
            at=2;
            if(at<words.Count && words[at]=="and" && ++at==words.Count) return false;
        }
        if(at==words.Count) return number>0;
        int small=Array.IndexOf(Small,words[at]);
        if(small>=0 && at==words.Count-1) {
            number+=small;
            return true;
        }
        int tens=Array.IndexOf(Tens,words[at]);
        if(tens<2) return false;
        number+=tens*10;
        if(++at==words.Count) return true;
        int unit=Array.IndexOf(Small,words[at]);
        if(unit is <1 or >9 || at!=words.Count-1) return false;
        number+=unit;
        return true;
    }
}
