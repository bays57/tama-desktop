using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        const string LookKey="appearance-v1";
        internal Look Body {get;private set;}
        internal bool DragonLook{get{return Body==Look.Dragon;}}
        internal event Action<Look> LookChanged;
        readonly string originalPersona;
        string persona;
        readonly string appearanceKey;
        // The persona for a request.
        string Role{get{return persona+Body.Company(History);}}
        Look ReadAppearance(){
            try{return Look.Find(Notebook.LoadPrivate(appearanceKey));}
            catch(InvalidOperationException){return Look.Cloud;}
        }
        static string Text(string resource){
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(resource),Encoding.UTF8))return reader.ReadToEnd();
        }
        internal static string PersonaFor(string original,Look look){
            if(look==Look.Reo)return Text("ReoPersona");
            if(look!=Look.Dragon)return original;
            int start=original.IndexOf('\n');
            string shared=start<0?"":original.Substring(start);
            return "あなたは「たま」。今は「青晶の竜」の姿をしている。青緑の鱗、金色の角と瞳、紫水晶色の翼、先端に琥珀の飾りが光る長いしっぽ。胸にはしずく形の水晶の首飾りを着けている。"+shared;
        }
        void SetAppearance(Look look){
            if(Body==null||Body.Who!=look.Who)LoadPersonality(look);
            var speech=voice as Voice;
            if(speech!=null)speech.SetReo(look==Look.Reo);
            Body=look;persona=profile.Compose(originalPersona,look);
            appIcon.Source=AppIcon.For(look).Picture;
            // Without an icon of its own, a window has the one of the program file.
            Icon=look==Look.Reo?AppIcon.Reo.Window():null;
        }
        // たま can change bodies at any time. れお is someone else, and does not take over in the middle of a reply or a call.
        internal bool CanBecome(Look look){return look.Who==Body.Who||(CanEditPersonality&&voiceDialog==null);}
        internal bool ApplyLook(Look look){
            if(look==Body)return true;
            if(!CanBecome(look))return false;
            try{Notebook.SavePrivate(appearanceKey,look.Id);}
            catch(InvalidOperationException){return false;}
            bool other=look.Who!=Body.Who;
            SetAppearance(look);
            if(other){Introduce();UpdateInfo();}
            if(LookChanged!=null)LookChanged(look);
            if(!inCall&&!listening&&!handsFree&&pending==null){
                if(other||History.Count==0)RenderHistory();
                if(other&&personalityUnreadable)SetStatus(UnreadableNotice,true);
                else SetStatus(!other?"たまの姿を「"+look.Name+"」にしました。":look==Look.Reo?"れおに替わりました。性格と話し方、声も変わります。":
                    "たまに戻りました。姿は「"+look.Name+"」です。");
            }
            return true;
        }
    }
}
