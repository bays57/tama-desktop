using System;
using System.Windows;
using System.Windows.Controls;

namespace NagiDesk
{
    internal static class VoicePanelTests
    {
        [STAThread]
        static int Main(string[] args){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Chat host=null;
            try{
                host=new Chat(delegate{});
                host.ExerciseVoicePanel(args.Length==1&&args[0]=="--cached");
                Console.WriteLine("PASS: K and six native previews, switching, stop, cancel, local choice and fake output.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{if(host!=null)host.Finish();app.Shutdown();}
        }
    }
    internal sealed partial class Chat
    {
        internal void ExerciseVoicePanel(bool cached){
            var original=chosenStyle;
            if(!voiceSettings.IsEnabled)throw new Exception("settings unavailable");
            var dialog=new VoiceDialog(this,cached,original);
            dialog.Exercise(false);
            if(chosenStyle!=original||previewMouth>=0)throw new Exception("cancel changed selection");
            provider.SelectedIndex=5;
            dialog=new VoiceDialog(this,cached,original);
            dialog.Exercise(true);
            if(chosenStyle!=VoiceStyle.All[0]||linkText.Text!=(DirectCotton.Enabled?"K わたあめ":chosenStyle.Name)||previewMouth>=0)
                throw new Exception("local selection or refresh");
        }
        sealed partial class VoiceDialog
        {
            int plays,stops;
            VoiceStyle stored;
            internal VoiceDialog(Chat host,bool cached,VoiceStyle original):this(host,true){
                player.Dispose();
                player=new VoicePlayer(value=>host.previewMouth=value,StopPreview,stream=>{
                    if(stream.Length<24044)throw new Exception("wave");
                    plays++;
                    return ()=>{stops++;};
                });
                sampleFor=item=>{
                    if(cached){
                        byte[] data=item.ReadSample();
                        if(data==null)throw new Exception("missing "+item.Id);
                        if(plays<6)Console.WriteLine("Verified "+item.Id+" "+data.Length/48+" ms");
                        return data;
                    }
                    var bytes=new byte[48000];bytes[1]=16;return bytes;
                };
                designSampleFor=item=>{
                    if(item.Id!="K")throw new Exception("direct call requested a different sample");
                    var bytes=new byte[48000];bytes[1]=16;return bytes;
                };
                persist=item=>stored=item;
            }
            internal void Exercise(bool commit){
                // Switch views directly. The actual preference buttons persist
                // to this Windows user's profile and are never clicked here.
                SetDirectView(true);
                if(!directTab||cottonPage.Visibility!=Visibility.Visible||nativePage.Visibility!=Visibility.Collapsed)
                    throw new Exception("K panel");
                cottonListen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(audibleDesign==null||audibleDesign.Id!="K"||plays!=1||stops!=0||stored!=null)
                    throw new Exception("K sample");
                SetDirectView(false);
                if(!directTab||directPage.Visibility!=Visibility.Visible||nativePage.Visibility!=Visibility.Visible||
                    cottonPage.Visibility!=Visibility.Collapsed||stops!=1||audibleDesign!=null||host.previewMouth>=0)
                    throw new Exception("direct tab");
                plays=stops=0;
                for(int i=0;i<listens.Length;i++){
                    listens[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(choice!=VoiceStyle.All[i]||audible!=choice||plays!=i+1||stops!=i||host.previewMouth<0)
                        throw new Exception("switch");
                }
                listens[5].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(audible!=null||host.previewMouth>=0||local.IsEnabled)throw new Exception("stop");
                listens[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!local.IsEnabled)throw new Exception("local unavailable");
                if(commit)local.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));else Close();
                if(!closed||stops!=plays||account.Selected!="glimmer"||stored!=(commit?VoiceStyle.All[0]:null))
                    throw new Exception("close or storage");
            }
        }
    }
}
