#if UNITY_EDITOR_WIN
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Raid.Editor
{
    // Capture only the authoring window created by this editor process.
    internal static class CreatureEditorWindowPixels
    {
        delegate bool EnumProc(IntPtr h,IntPtr param);
        [StructLayout(LayoutKind.Sequential)] struct RectI { public int left,top,right,bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Point { public int x,y; }
        [StructLayout(LayoutKind.Sequential)] struct Dib
        {
            public int header,width,height;
            public ushort planes,bits;
            public uint compression,imageSize;
            public int xppm,yppm;
            public uint colours,important;
        }
        [DllImport("user32")] static extern bool EnumWindows(EnumProc callback,IntPtr arg);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32")] static extern bool GetClientRect(IntPtr h,out RectI rect);
        [DllImport("user32")] static extern bool ClientToScreen(IntPtr h,ref Point pos);
        [DllImport("user32")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h,uint type);
        [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
        [DllImport("user32")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
        [DllImport("user32")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Dib info,uint mode,out IntPtr bits,IntPtr section,uint offset);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32")] static extern bool BitBlt(IntPtr dst,int x,int y,int width,int height,IntPtr src,int sx,int sy,uint op);

        static IntPtr Find(string title)
        {
            uint own=(uint)Process.GetCurrentProcess().Id;
            var result=IntPtr.Zero;
            var labels=new StringBuilder();
            EnumWindows((h,arg)=>{
                GetWindowThreadProcessId(h,out var owner);
                if(owner!=own || !IsWindowVisible(h))return true;
                var text=new StringBuilder(300);GetWindowText(h,text,text.Capacity);
                labels.Append('[').Append(text).Append(']');
                var caption=text.ToString();
                if(!string.Equals(caption,title,StringComparison.OrdinalIgnoreCase) &&
                    !(title=="Creature Profile Inspector" && caption=="Inspector"))return true;
                result=h;return false;
            },IntPtr.Zero);
            if(result==IntPtr.Zero)throw new InvalidOperationException("Cannot identify the Unity utility window "+title+". Unity windows "+labels);
            return result;
        }

        internal static void Raise(string title)
        {
            var hwnd=Find(title);
            SetWindowPos(hwnd,new IntPtr(-1),0,0,0,0,0x53);
        }

        internal static Texture2D Capture(string title)
        {
            var hwnd=Find(title);
            GetClientRect(hwnd,out var rect);
            int width=rect.right,height=rect.bottom;
            if(width<128 || height<128)throw new InvalidOperationException("Authoring window has no client surface.");
            var origin=new Point();ClientToScreen(hwnd,ref origin);
            bool visible=true;
            for(int y=0;y<5;y++)for(int x=0;x<5;x++)
            {
                var p=new Point{x=origin.x+6+(width-13)*x/4,y=origin.y+6+(height-13)*y/4};
                if(GetAncestor(WindowFromPoint(p),2)!=hwnd)visible=false;
            }
            IntPtr screen=GetDC(IntPtr.Zero),mem=CreateCompatibleDC(screen);
            var dib=new Dib{header=40,width=width,height=height,planes=1,bits=32};
            IntPtr bmp=CreateDIBSection(screen,ref dib,0,out var pixels,IntPtr.Zero,0);
            IntPtr old=SelectObject(mem,bmp);
            try
            {
                // For composited previews prefer the visible client, after a 5x5 process/window ownership check.
                bool ok=visible && BitBlt(mem,0,0,width,height,screen,origin.x,origin.y,0x00CC0020);
                if(!ok)ok=PrintWindow(hwnd,mem,3);
                if(!ok)throw new InvalidOperationException("The requested Unity window did not render.");
                var data=new byte[width*height*4];
                Marshal.Copy(pixels,data,0,data.Length);
                int low=255,high=0;
                for(int i=0;i<data.Length;i+=4)
                {
                    if(i%64==0){low=Math.Min(low,data[i]);high=Math.Max(high,data[i]);}
                    byte blue=data[i];data[i]=data[i+2];data[i+2]=blue;data[i+3]=255;
                }
                if(high-low<24)throw new InvalidOperationException("The requested Unity window rendered a blank surface.");
                var result=new Texture2D(width,height,TextureFormat.RGBA32,false);
                result.LoadRawTextureData(data);result.Apply();return result;
            }
            finally
            {
                SelectObject(mem,old);DeleteObject(bmp);DeleteDC(mem);ReleaseDC(IntPtr.Zero,screen);
            }
        }
    }
}
#endif