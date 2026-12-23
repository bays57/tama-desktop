using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace NagiDesk
{
    // No microphone, speaker, Codex process or account request. The storage
    // round-trip uses its own one-time notebook ID, never the user's choice.
    internal static class DesignGalleryTests
    {
        internal static void Expect(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("Design gallery: "+label);
        }

        static Dictionary<TamaDesign,byte[]> Samples()
        {
            Expect(TamaDesign.All.Length==16,"16 designs");
            var samples=new Dictionary<TamaDesign,byte[]>();
            var window=new byte[960]; // 20 ms of 24 kHz mono PCM16
            for(int i=0;i<TamaDesign.All.Length;i++){
                var item=TamaDesign.All[i];
                Expect(item.Id==((char)('A'+i)).ToString(),"A through P in order");
                Expect(!String.IsNullOrWhiteSpace(item.Name)&&!String.IsNullOrWhiteSpace(item.Blend)
                    &&!String.IsNullOrWhiteSpace(item.Description),"metadata "+item.Id);
                byte[] pcm=item.ReadSample();
                Expect(pcm!=null&&pcm.Length%2==0&&pcm.Length>=2500*48&&pcm.Length<=8500*48,"length "+item.Id);
                Expect(BitConverter.ToUInt32(pcm,0)!=0x46464952,"raw audio without RIFF header "+item.Id);
                int audible=0;
                for(int j=0;j+window.Length<=pcm.Length;j+=window.Length){
                    Buffer.BlockCopy(pcm,j,window,0,window.Length);
                    if(PcmAudio.Energy(window,window.Length)>.05)audible+=20;
                }
                Expect(audible>=600,"non-silent speech "+item.Id);
                foreach(var previous in samples)
                    Expect(!previous.Value.SequenceEqual(pcm),"duplicate "+item.Id+" / "+previous.Key.Id);
                samples.Add(item,pcm);
            }
            return samples;
        }

        static void Storage()
        {
            string id="test-design-"+Guid.NewGuid().ToString("N");
            try{
                Expect(TamaDesign.Load(id)==null,"unsaved design");
                foreach(var item in TamaDesign.All){
                    item.Save(id);
                    Expect(TamaDesign.Load(id)==item,"stored selection "+item.Id);
                }
                Notebook.SavePrivate(id,"not-a-design");
                Expect(TamaDesign.Load(id)==null,"unknown design");
            }finally{Notebook.SavePrivate(id,"");}
        }

        [STAThread]
        static int Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Chat host=null;
            try{
                var samples=Samples();
                Storage();
                host=new Chat(delegate{},null,"test-gallery-"+Guid.NewGuid().ToString("N"));
                host.ExerciseDesignGallery(samples);
                Console.WriteLine("PASS: 16 distinct audible samples, A/B comparison, cancel, independent storage and direct-call isolation.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{if(host!=null)host.Finish();app.Shutdown();}
        }
    }

    internal sealed partial class Chat
    {
        internal void ExerciseDesignGallery(Dictionary<TamaDesign,byte[]> samples)
        {
            var style=chosenStyle;
            var standalone=new VoiceDialog(this,false,true);
            standalone.CheckStandalone();
            int source=provider.SelectedIndex;
            foreach(bool commit in new[]{false,true}){
                var gallery=new VoiceDialog(this,samples);
                gallery.ExerciseDesigns(commit);
                DesignGalleryTests.Expect(chosenStyle==style&&provider.SelectedIndex==source&&previewMouth<0,
                    "unchanged direct voice, provider and mouth after close");
            }
        }

        sealed partial class VoiceDialog
        {
            internal void CheckStandalone()
            {
                DesignGalleryTests.Expect(galleryOnly&&Owner==null&&!Topmost&&!checkedAccount,"standalone gallery");
                ShowVoiceTab(true);
                DesignGalleryTests.Expect(!directTab&&!checkedAccount&&!reading&&account==null,"no account in standalone gallery");
                Close();
            }
            int galleryStarts,galleryStops,galleryWrites;
            bool rejectClip,rejectWrite;
            TamaDesign recordedDesign,requestedDesign;

            internal VoiceDialog(Chat owner,Dictionary<TamaDesign,byte[]> samples):this(owner,true)
            {
                // The example constructor supplies an in-memory account and has
                // no Loaded handler for real account access. Keep the window hidden.
                player.Dispose();
                player=new VoicePlayer(v=>host.previewMouth=v,StopPreview,stream=>{
                    var expected=VoicePlayer.ForComparison(samples[requestedDesign]);
                    DesignGalleryTests.Expect(galleryStarts==galleryStops,"overlapping previews");
                    DesignGalleryTests.Expect(stream.Length==expected.Length+44
                        &&stream.ToArray().Skip(44).SequenceEqual(expected),"wrong audition data");
                    galleryStarts++;
                    return ()=>{galleryStops++;};
                });
                designSampleFor=item=>{
                    requestedDesign=item;
                    return rejectClip?null:samples[item];
                };
                persistDesign=item=>{
                    if(rejectWrite)throw new InvalidOperationException();
                    galleryWrites++;recordedDesign=item;
                };
                savedDesign=null;currentDesign=TamaDesign.All[6];
                RefreshGallery();
            }

            static void TapDesignButton(Button button)
            {
                DesignGalleryTests.Expect(button!=null&&button.IsEnabled,"disabled control");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }

            internal void ExerciseDesigns(bool commit)
            {
                Action<bool,string> check=DesignGalleryTests.Expect;
                var catalog=TamaDesign.All;
                var original=choice;
                check(account!=null&&checkedAccount&&account.Selected=="glimmer","mock account");
                check(!directTab&&designListens.Length==16&&!compareDesign.IsEnabled
                    &&audibleDesign==null&&host.previewMouth<0,"silent gallery by default");
                for(int i=0;i<catalog.Length;i++){
                    TapDesignButton(designListens[i]);
                    check(currentDesign==catalog[i]&&audibleDesign==currentDesign&&requestedDesign==currentDesign,
                        "switch to "+catalog[i].Id);
                    check(galleryStarts==i+1&&galleryStops==i&&host.previewMouth>=0,"single active audition");
                    check(designTitle.Text.Contains(currentDesign.Name)&&designInfo.Text==currentDesign.Description,
                        "selected metadata");
                }
                TapDesignButton(designListens[15]);
                check(audibleDesign==null&&galleryStops==16&&host.previewMouth<0,"second tap stops");
                SelectDesign(catalog[0]);TapDesignButton(pinDesign);SelectDesign(catalog[6]);
                check(galleryStarts==16&&pinnedDesign==catalog[0]&&currentDesign==catalog[6],"silent pin and select");
                TapDesignButton(designListens[6]);TapDesignButton(compareDesign);
                check(requestedDesign==catalog[0]&&audibleDesign==pinnedDesign&&currentDesign==catalog[6],
                    "compare pinned without changing candidate");
                TapDesignButton(compareDesign);
                check(audibleDesign==null&&host.previewMouth<0,"stop comparison");
                TapDesignButton(pinDesign);
                check(pinnedDesign==null&&!compareDesign.IsEnabled,"release pin");
                TapDesignButton(designListens[2]);player.Advance(20000);
                check(audibleDesign==null&&host.previewMouth<0&&galleryStops==galleryStarts,"natural finish");
                rejectClip=true;TapDesignButton(designListens[1]);rejectClip=false;
                check(audibleDesign==null&&galleryStops==galleryStarts&&!String.IsNullOrWhiteSpace(designStatus.Text),
                    "missing sample stays local");
                TapDesignButton(designListens[6]);
                check(checkedAccount,"mock account before tab switch");
                TapDesignButton(codexTab);
                check(directTab&&audibleDesign==null&&host.previewMouth<0&&audible==null,"direct tab stops playback");
                TapDesignButton(galleryTab);
                check(!directTab&&currentDesign==catalog[6]&&galleryWrites==0&&galleryStarts==galleryStops,
                    "tab switch preserves unsaved candidate");
                if(commit){
                    rejectWrite=true;TapDesignButton(saveDesign);rejectWrite=false;
                    check(savedDesign==null&&recordedDesign==null&&!closed&&saveDesign.IsEnabled,"save retry");
                    int before=galleryStarts;
                    TapDesignButton(saveDesign);
                    check(recordedDesign==catalog[6]&&savedDesign==recordedDesign&&!closed&&!saveDesign.IsEnabled
                        &&galleryStarts==before,"save without playback or closing");
                }
                TapDesignButton(designListens[9]);
                check(saveDesign.IsEnabled&&audibleDesign==catalog[9],"new choice after save or cancel");
                TapDesignButton(close);
                check(closed&&galleryStarts==galleryStops&&host.previewMouth<0,"close stops audition");
                check(galleryWrites==(commit?1:0)&&recordedDesign==(commit?catalog[6]:null),"cancel does not commit");
                check(account.Selected=="glimmer"&&choice==original&&!busy&&!writing&&!reading,"direct preset untouched");
            }
        }
    }
}
