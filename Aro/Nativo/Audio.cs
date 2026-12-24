using System;
using System.Runtime.InteropServices;

namespace Aro.Nativo
{
    // Liga / desliga o microfone (o dispositivo de gravacao predefinido)
    // e da acesso ao volume da saida de som (para a barra de tarefas).
    // Usa o Core Audio do Windows (IMMDeviceEnumerator + IAudioEndpointVolume).

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate([MarshalAs(UnmanagedType.LPStruct)] Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object anInterface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        [PreserveSig] int GetChannelCount(out uint channelCount);
        [PreserveSig] int SetMasterVolumeLevel(float levelDB, ref Guid eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDB);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDB, ref Guid eventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDB);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioEndpointVolumeCallback
    {
        [PreserveSig] int OnNotify(IntPtr dados);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom
    {
    }

    public static class Audio
    {
        private const int eRender = 0;
        private const int eMultimedia = 1;
        private const int eCapture = 1;
        private const int eCommunications = 2;
        private const int eConsole = 0;
        private const int CLSCTX_ALL = 23;

        private static IAudioEndpointVolume AbrirMicrofone()
        {
            IMMDeviceEnumerator enumerador = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice dispositivo;
            if (enumerador.GetDefaultAudioEndpoint(eCapture, eCommunications, out dispositivo) != 0 || dispositivo == null)
            {
                if (enumerador.GetDefaultAudioEndpoint(eCapture, eConsole, out dispositivo) != 0 || dispositivo == null)
                {
                    return null;
                }
            }
            return AbrirVolume(dispositivo);
        }

        // Volume da saida de som predefinida (null = nao ha)
        internal static IAudioEndpointVolume AbrirSaida()
        {
            IMMDeviceEnumerator enumerador = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice dispositivo;
            if (enumerador.GetDefaultAudioEndpoint(eRender, eMultimedia, out dispositivo) != 0 || dispositivo == null)
            {
                return null;
            }
            return AbrirVolume(dispositivo);
        }

        private static IAudioEndpointVolume AbrirVolume(IMMDevice dispositivo)
        {
            object volume;
            if (dispositivo.Activate(typeof(IAudioEndpointVolume).GUID, CLSCTX_ALL, IntPtr.Zero, out volume) != 0)
            {
                return null;
            }
            return volume as IAudioEndpointVolume;
        }

        // null = nao ha microfone
        public static bool? MicrofoneDesligado()
        {
            try
            {
                IAudioEndpointVolume volume = AbrirMicrofone();
                if (volume == null)
                {
                    return null;
                }
                bool mudo;
                volume.GetMute(out mudo);
                return mudo;
            }
            catch
            {
                return null;
            }
        }

        // Devolve o novo estado (true = desligado) ou null se falhou
        public static bool? TrocarMicrofone()
        {
            try
            {
                IAudioEndpointVolume volume = AbrirMicrofone();
                if (volume == null)
                {
                    return null;
                }
                bool mudo;
                volume.GetMute(out mudo);
                Guid contexto = Guid.Empty;
                volume.SetMute(mudo == false, ref contexto);
                return mudo == false;
            }
            catch
            {
                return null;
            }
        }
    }
}
