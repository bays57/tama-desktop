using System;
using System.Text.RegularExpressions;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        internal static readonly string[] ReoActs={"reoProud","reoHero","reoCross","reoRoar"};
        internal static readonly string[] ReoNames={"胸を張る","ヒーロー飛び","腕組み","小さな雄叫び"};
        static readonly double[] ReoLengths={2.9,3.1,3.3,2.8};

        internal static double ReoDuration(string mood)
        {
            int i=Array.IndexOf(ReoActs,mood);
            return i<0?0:ReoLengths[i];
        }
    }

    internal sealed partial class Chat
    {
        static readonly string[] ReoExamples={"胸を張って","ヒーロー飛びして","腕組みして","小さな雄叫び"};

        // The usual names, punctuation and polite endings have already been stripped.
        // Match whole requests so that discussing the same action in a game does not trigger it.
        static string ReoGesture(string text)
        {
            text=Regex.Replace(text,@"(?:みて|みせて|見せて)$","");
            if(Regex.IsMatch(text,@"^(?:胸|むね)を?(?:張って|はって|張る)$"))return "reoProud";
            if(Regex.IsMatch(text,@"^ヒーロー(?:(?:飛び|とび)(?:を?して|を)?|(?:みたいに|のように)(?:飛んで|とんで))$"))return "reoHero";
            if(Regex.IsMatch(text,@"^(?:腕|うで)(?:(?:組み|ぐみ)(?:を?して|を)?|を?(?:組んで|くんで))$"))return "reoCross";
            if(Regex.IsMatch(text,@"^(?:(?:小さな|ちいさな|小さく|ちいさく)?(?:雄叫び|雄たけび|おたけび)(?:を?(?:上げて|あげて|して)|を)?|(?:小さく|ちいさく)?(?:吠えて|ほえて))$"))return "reoRoar";
            return null;
        }
    }
}
