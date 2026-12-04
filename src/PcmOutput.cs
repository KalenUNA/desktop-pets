using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace DeskTrio {
    // Keep the shared output open across a run of short taps. Audio is submitted on the UI thread.
    sealed class PcmOutput:IDisposable {
        [StructLayout(LayoutKind.Sequential,Pack=2)]struct Format{public ushort Tag,Channels;public uint Rate,BytesPerSecond;public ushort Align,Bits,Extra;}
        [StructLayout(LayoutKind.Sequential)]struct Header{public IntPtr Data;public uint Length,Recorded;public IntPtr User;public uint Flags,Loops;public IntPtr Next,Reserved;}
        [DllImport("winmm.dll")]static extern uint waveOutOpen(out IntPtr device,uint id,ref Format f,IntPtr callback,IntPtr instance,uint flags);
        [DllImport("winmm.dll")]static extern uint waveOutPrepareHeader(IntPtr d,IntPtr h,int n);
        [DllImport("winmm.dll")]static extern uint waveOutWrite(IntPtr d,IntPtr h,int n);
        [DllImport("winmm.dll")]static extern uint waveOutUnprepareHeader(IntPtr d,IntPtr h,int n);
        [DllImport("winmm.dll")]static extern uint waveOutReset(IntPtr d);
        [DllImport("winmm.dll")]static extern uint waveOutClose(IntPtr d);
        sealed class Clip:IDisposable{
            public IntPtr HeaderPtr,Data;
            public void Dispose(){Marshal.FreeHGlobal(HeaderPtr);Marshal.FreeHGlobal(Data);}
        }
        static readonly int bytes=Marshal.SizeOf(typeof(Header));
        readonly Dictionary<Cue,Clip> clips=new Dictionary<Cue,Clip>();
        IntPtr device;double last;
        public uint Error{get;private set;}
        bool Open(){
            if(device!=IntPtr.Zero)return true;
            var fmt=new Format{Tag=1,Channels=1,Rate=24000,BytesPerSecond=48000,Align=2,Bits=16};
            Error=waveOutOpen(out device,0xffffffff,ref fmt,IntPtr.Zero,IntPtr.Zero,0);
            return Error==0;
        }
        Clip Load(Cue cue){
            Clip clip;if(clips.TryGetValue(cue,out clip))return clip;
            using(var input=PetSounds.Wave(cue))using(var reader=new BinaryReader(input)){
                input.Position=12;
                while(input.Position+8<=input.Length){
                    uint tag=reader.ReadUInt32();int n=reader.ReadInt32();if(n<0||n>input.Length-input.Position)break;
                    if(tag!=0x61746164){input.Position+=n+(n&1);continue;}
                    var data=reader.ReadBytes(n);
                    clip=new Clip{Data=Marshal.AllocHGlobal(n),HeaderPtr=Marshal.AllocHGlobal(bytes)};
                    Marshal.Copy(data,0,clip.Data,n);
                    Marshal.StructureToPtr(new Header{Data=clip.Data,Length=(uint)n},clip.HeaderPtr,false);
                    Error=waveOutPrepareHeader(device,clip.HeaderPtr,bytes);
                    if(Error!=0){clip.Dispose();return null;}
                    clips.Add(cue,clip);return clip;
                }
            }
            throw new InvalidDataException("Missing PCM data");
        }
        public bool Play(Cue cue,double now){
            last=now;if(!Open())return false;
            var clip=Load(cue);if(clip==null)return false;
            var state=(Header)Marshal.PtrToStructure(clip.HeaderPtr,typeof(Header));
            if((state.Flags&16)!=0)return true;
            Error=waveOutWrite(device,clip.HeaderPtr,bytes);
            if(Error!=0){Dispose();return false;}return true;
        }
        public void Idle(double now){if(device!=IntPtr.Zero&&now-last>4)Dispose();}
        public void Reset(){if(device!=IntPtr.Zero)waveOutReset(device);}
        public void Dispose(){
            if(device==IntPtr.Zero)return;
            waveOutReset(device);
            foreach(var clip in clips.Values){waveOutUnprepareHeader(device,clip.HeaderPtr,bytes);clip.Dispose();}
            clips.Clear();waveOutClose(device);device=IntPtr.Zero;
        }
    }
}
