using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using Windows.Foundation;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;

namespace NagiDesk
{
    // A choice is bound to this window and process. Never retarget by title or
    // fall back to a desktop screenshot, even when the game is fully obscured.
    internal sealed class GameWindow
    {
        public readonly string Title, AppName;
        readonly IntPtr handle;
        readonly int pid, tid;
        readonly DateTime started;
        int capturing;

        delegate bool EnumProc(IntPtr window,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern int GetWindowText(IntPtr h,StringBuilder text,int length);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int key,out int value,int size);

        GameWindow(IntPtr h,Process process,int thread,string title)
        {
            handle=h;pid=process.Id;tid=thread;started=process.StartTime.ToUniversalTime();
            AppName=process.ProcessName;Title=title;
        }
        public override string ToString(){return Title+"　("+AppName+")";}

        static string Caption(IntPtr h)
        {
            var text=new StringBuilder(1025);
            int n=GetWindowText(h,text,text.Capacity);
            return n>0&&n<text.Capacity-1?text.ToString():null;
        }
        // Editors mark unsaved work in the title of the same window, as in "Level*" and "(*) Level".
        static string Unmarked(string title)
        {
            return title==null?null:title.Replace("(*)","").Replace("*","").Trim();
        }
        static bool Visible(IntPtr h)
        {
            int cloaked;
            return IsWindowVisible(h)&&!IsIconic(h)&&
                DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked==0; // DWMWA_CLOAKED
        }
        public static GameWindow[] List()
        {
            var choices=new List<GameWindow>();
            int self;
            using(var process=Process.GetCurrentProcess())self=process.Id;
            var shell=GetShellWindow();
            EnumWindows(delegate(IntPtr h,IntPtr data){
                int id;
                int thread=GetWindowThreadProcessId(h,out id);
                if(thread==0||id==self||h==shell||!Visible(h)||
                    (GetWindowLong(h,-20)&0x80)!=0)return true; // WS_EX_TOOLWINDOW
                string title=Caption(h);
                if(string.IsNullOrWhiteSpace(title))return true;
                try{
                    using(var p=Process.GetProcessById(id))choices.Add(new GameWindow(h,p,thread,title));
                }catch(ArgumentException){} // Exited, or inaccessible.
                 catch(InvalidOperationException){}
                 catch(System.ComponentModel.Win32Exception){}
                return true;
            },IntPtr.Zero);
            return choices.ToArray();
        }
        public bool IsValid
        {
            get{
                int id;
                if(GetWindowThreadProcessId(handle,out id)!=tid||id!=pid||Unmarked(Caption(handle))!=Unmarked(Title))return false;
                try{
                    using(var p=Process.GetProcessById(id))return p.StartTime.ToUniversalTime()==started;
                }catch(ArgumentException){return false;}
                 catch(InvalidOperationException){return false;}
                 catch(System.ComponentModel.Win32Exception){return false;}
            }
        }
        public bool IsForeground{get{return GetForegroundWindow()==handle&&Visible(handle);}}

        sealed class Unavailable : InvalidOperationException
        {
            public Unavailable(string message):base(message){}
        }
        internal sealed class BlankFrameException : InvalidOperationException
        {
            public BlankFrameException():base("画面が真っ暗か単色です。ゲームを表示してもう一度試してください。"){}
        }
        void RequireTarget()
        {
            if(!IsValid)throw new Unavailable("ゲームが閉じたか、タイトルが変わりました。ウィンドウを選び直してください。");
            if(!Visible(handle))throw new Unavailable("ゲームを最小化せずに表示してください。");
        }
        // Called on a worker. Each read opens a single-window capture session
        // only for the time it takes to obtain one frame. Caller owns the copy.
        public Bitmap Capture()
        {
            if(Interlocked.Exchange(ref capturing,1)!=0)throw new Unavailable("画面を取得中です。");
            Bitmap result=null;
            try{
                RequireTarget();
                result=ReadFrame();
                RequireTarget();
                if(!HasContent(result))throw new BlankFrameException();
                var copy=result;result=null;return copy;
            }catch(Unavailable){throw;}
             catch(BlankFrameException){throw;}
             catch(Exception){throw new InvalidOperationException("画面を取得できません。キャプチャの許可やゲームのウィンドウ表示を確認してください。");}
            finally{
                if(result!=null)result.Dispose();
                Interlocked.Exchange(ref capturing,0);
            }
        }
        static bool HasContent(Bitmap image)
        {
            // Ignore title bar, borders and isolated bright pixels in otherwise
            // black images, e.g. an unsupported exclusive fullscreen surface.
            Color first=image.GetPixel(image.Width/2,image.Height/2);
            int hits=0,lit=0;
            for(int y=3;y<19;y++)for(int x=2;x<38;x++){
                var c=image.GetPixel(x*image.Width/40,y*image.Height/20);
                if(c.R+c.G+c.B>24)lit++;
                if(Math.Abs(c.R-first.R)+Math.Abs(c.G-first.G)+Math.Abs(c.B-first.B)>12)hits++;
                if(hits>=4&&lit>=4)return true;
            }
            return false;
        }

        [ComImport,Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IGraphicsCaptureItemInterop { IntPtr CreateForWindow(IntPtr h,ref Guid iid); }
        [ComImport,Guid("5b0d3235-4dba-4d44-865e-8f1d0e4fd04d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMemoryBufferByteAccess { void GetBuffer(out IntPtr address,out uint bytes); }
        [DllImport("d3d11.dll",ExactSpelling=true,PreserveSig=false)]
        static extern void D3D11CreateDevice(IntPtr adapter,int driverType,IntPtr software,int flags,
            IntPtr featureLevels,int count,int version,out IntPtr device,IntPtr level,IntPtr context);
        [DllImport("d3d11.dll",ExactSpelling=true,PreserveSig=false)]
        static extern void CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr result);

        static IDirect3DDevice GraphicsDevice()
        {
            IntPtr d3d=IntPtr.Zero,dxgi=IntPtr.Zero,device=IntPtr.Zero;
            var iid=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); // IDXGIDevice
            try{
                // Hardware driver, D3D11_CREATE_DEVICE_BGRA_SUPPORT, D3D11_SDK_VERSION.
                D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out d3d,IntPtr.Zero,IntPtr.Zero);
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d,ref iid,out dxgi));
                CreateDirect3D11DeviceFromDXGIDevice(dxgi,out device);
                return (IDirect3DDevice)Marshal.GetObjectForIUnknown(device);
            }finally{
                if(device!=IntPtr.Zero)Marshal.Release(device);
                if(dxgi!=IntPtr.Zero)Marshal.Release(dxgi);
                if(d3d!=IntPtr.Zero)Marshal.Release(d3d);
            }
        }
        Bitmap ReadFrame()
        {
            if(!GraphicsCaptureSession.IsSupported())throw new Unavailable("この環境では Windows の画面キャプチャが使えません。");
            var factory=(IGraphicsCaptureItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
            var iid=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760"); // IGraphicsCaptureItem
            IntPtr ptr=factory.CreateForWindow(handle,ref iid);
            GraphicsCaptureItem item;
            try{item=(GraphicsCaptureItem)Marshal.GetObjectForIUnknown(ptr);}
            finally{Marshal.Release(ptr);}
            var size=item.Size;
            if(size.Width<120||size.Height<90||(long)size.Width*size.Height>15000000)
                throw new Unavailable("ゲームのウィンドウの大きさを調整してください。");
            using(var device=GraphicsDevice())
            using(var pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,1,size))
            using(var session=pool.CreateCaptureSession(item)){
                RequireTarget();
                session.StartCapture();
                var timer=Stopwatch.StartNew();
                Direct3D11CaptureFrame frame;
                while((frame=pool.TryGetNextFrame())==null){
                    if(timer.ElapsedMilliseconds>1600)throw new TimeoutException();
                    Thread.Sleep(12);
                }
                using(frame){
                    if(frame.ContentSize.Width!=size.Width||frame.ContentSize.Height!=size.Height)
                        throw new Unavailable("ゲームのサイズが変わりました。もう一度試してください。");
                    using(var surface=frame.Surface)return ReadPixels(surface);
                }
            }
        }
        static Bitmap ReadPixels(IDirect3DSurface surface)
        {
            var copy=SoftwareBitmap.CreateCopyFromSurfaceAsync(surface);
            var timer=Stopwatch.StartNew();
            while(copy.Status==AsyncStatus.Started){
                if(timer.ElapsedMilliseconds>1200){copy.Cancel();throw new TimeoutException();}
                Thread.Sleep(4);
            }
            using(var pixels=copy.GetResults())
            using(var locked=pixels.LockBuffer(BitmapBufferAccessMode.Read))
            using(var memory=locked.CreateReference()){
                IntPtr data;uint bytes;
                ((IMemoryBufferByteAccess)memory).GetBuffer(out data,out bytes);
                var plane=locked.GetPlaneDescription(0);
                int w=pixels.PixelWidth,h=pixels.PixelHeight;
                if(data==IntPtr.Zero||plane.StartIndex<0||plane.Stride<4*w||
                    plane.StartIndex+(long)(h-1)*plane.Stride+4*w>bytes)throw new InvalidOperationException();
                // Clone can leave a lazy reference to the mapped GPU buffer.
                // Finish the copy before the reference and the lock are released.
                using(var view=new Bitmap(w,h,plane.Stride,PixelFormat.Format32bppRgb,IntPtr.Add(data,plane.StartIndex))){
                    var image=new Bitmap(w,h,PixelFormat.Format32bppRgb);
                    try{
                        using(var g=Graphics.FromImage(image))g.DrawImageUnscaled(view,0,0);
                        return image;
                    }catch{image.Dispose();throw;}
                }
            }
        }
    }
}
