using System;
using System.Windows.Controls;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        const string LookKey="appearance-v1";
        internal bool DragonLook {get;private set;}
        internal event Action<bool> LookChanged;
        readonly Image portrait=new Image();
        readonly TextBlock epithet=Label("",12,Gold);
        readonly string originalPersona;
        string persona;
        readonly string appearanceKey;
        bool ReadAppearance(){
            try{return Notebook.LoadPrivate(appearanceKey)=="dragon";}
            catch(InvalidOperationException){return false;}
        }
        internal static string PersonaFor(string original,bool dragon){
            if(!dragon)return original;
            int start=original.IndexOf('\n');
            string shared=start<0?"":original.Substring(start);
            return "あなたは「たま」。今は「青晶の竜」の姿をしている。青緑の鱗、金色の角と瞳、紫水晶色の翼、先端に琥珀の飾りが光る長いしっぽ。胸にはしずく形の水晶の首飾りを着けている。"+shared;
        }
        void SetAppearance(bool dragon){
            DragonLook=dragon;persona=profile.Compose(originalPersona,dragon);
            portrait.Source=Familiar.Portrait(dragon);
            epithet.Text=dragon?"青晶の竜":"星雲の子";
        }
        internal bool ApplyLook(bool dragon){
            if(dragon==DragonLook)return true;
            try{Notebook.SavePrivate(appearanceKey,dragon?"dragon":"cloud");}
            catch(InvalidOperationException){return false;}
            SetAppearance(dragon);
            RefreshLink();
            if(LookChanged!=null)LookChanged(dragon);
            if(!inCall&&!listening&&!handsFree&&pending==null){
                if(History.Count==0)RenderHistory();
                SetStatus("たまの姿を「"+epithet.Text+"」にしました。");
            }
            return true;
        }
    }
}
