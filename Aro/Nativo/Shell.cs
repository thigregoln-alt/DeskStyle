using System;
using System.Runtime.InteropServices;

namespace Aro.Nativo
{
    // Interfaces COM da Shell do Windows.
    // Servem para: icones bonitos (grandes) das apps, a lista de todas as apps
    // instaladas (pasta "AppsFolder", a mesma do menu Iniciar) e o ID da app de uma janela.

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdnName, out IntPtr ppszName);
        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(Win32.SIZE size, int flags, out IntPtr phbm);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumShellItems
    {
        [PreserveSig]
        int Next(uint celt, [MarshalAs(UnmanagedType.Interface)] out IShellItem rgelt, out uint pceltFetched);
        [PreserveSig]
        int Skip(uint celt);
        [PreserveSig]
        int Reset();
        [PreserveSig]
        int Clone(out IEnumShellItems ppenum);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    // PROPVARIANT tem 24 bytes em 64 bits. So lemos o tipo e o ponteiro.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct PROPVARIANT
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr ponteiro;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint cProps);
        [PreserveSig]
        int GetAt(uint iProp, out PROPERTYKEY pkey);
        [PreserveSig]
        int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        [PreserveSig]
        int SetValue(ref PROPERTYKEY key, ref PROPVARIANT propvar);
        [PreserveSig]
        int Commit();
    }

    public static class Shell
    {
        public static readonly Guid IID_IShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
        public static readonly Guid IID_IEnumShellItems = new Guid("70629033-e363-4a28-a567-0db78006e6d7");
        public static readonly Guid IID_IPropertyStore = new Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");
        public static readonly Guid BHID_EnumItems = new Guid("94f60519-2850-4924-aa5a-d15e84868039");
        public static readonly Guid FOLDERID_AppsFolder = new Guid("1e87508d-89c2-42f0-8a7e-645a0f50ca58");

        public const uint SIGDN_NORMALDISPLAY = 0x00000000;
        public const uint SIGDN_PARENTRELATIVEPARSING = 0x80018001;

        public const int SIIGBF_BIGGERSIZEOK = 0x01;
        public const int SIIGBF_ICONONLY = 0x04;

        public const ushort VT_LPWSTR = 31;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem ppv);

        [DllImport("shell32.dll", PreserveSig = true)]
        public static extern int SHGetKnownFolderItem([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr hToken, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem ppv);

        [DllImport("shell32.dll", PreserveSig = true)]
        public static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore propertyStore);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int SHGetPropertyStoreFromParsingName(string pszPath, IntPtr pbc, int flags, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore propertyStore);

        [DllImport("ole32.dll")]
        public static extern int PropVariantClear(ref PROPVARIANT pvar);




        // Nome de um item da Shell (ex.: "Calculadora")
        public static string LerNome(IShellItem item, uint tipo)
        {
            IntPtr p = IntPtr.Zero;
            try
            {
                item.GetDisplayName(tipo, out p);
                return Marshal.PtrToStringUni(p);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (p != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(p);
                }
            }
        }

        private static readonly Guid FMTID_IdApp = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        private static readonly Guid FMTID_Atalho = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25");

        private static string LerTexto(IPropertyStore loja, Guid formato, uint numero)
        {
            PROPERTYKEY chave = new PROPERTYKEY();
            chave.fmtid = formato;
            chave.pid = numero;
            PROPVARIANT valor;
            if (loja.GetValue(ref chave, out valor) != 0)
            {
                return null;
            }
            string texto = null;
            if (valor.vt == VT_LPWSTR && valor.ponteiro != IntPtr.Zero)
            {
                texto = Marshal.PtrToStringUni(valor.ponteiro);
            }
            PropVariantClear(ref valor);
            return string.IsNullOrWhiteSpace(texto) ? null : texto;
        }

        // Le um atalho (.lnk): o programa que ele abre e o ID da app (qualquer um pode vir a null)
        public static void LerAtalho(string ficheiro, out string programa, out string idApp)
        {
            programa = null;
            idApp = null;
            IPropertyStore loja = null;
            try
            {
                if (SHGetPropertyStoreFromParsingName(ficheiro, IntPtr.Zero, 0, IID_IPropertyStore, out loja) != 0 || loja == null)
                {
                    return;
                }
                idApp = LerTexto(loja, FMTID_IdApp, 5);
                programa = LerTexto(loja, FMTID_Atalho, 2);
            }
            catch
            {
            }
            finally
            {
                if (loja != null)
                {
                    Marshal.ReleaseComObject(loja);
                }
            }
        }

        // ID da app de uma janela (AppUserModelID). E o que o Windows usa
        // para juntar janelas na barra de tarefas. Ex.: "Microsoft.Windows.Explorer"
        public static string LerIdApp(IntPtr hwnd)
        {
            IPropertyStore loja = null;
            try
            {
                if (SHGetPropertyStoreForWindow(hwnd, IID_IPropertyStore, out loja) != 0 || loja == null)
                {
                    return null;
                }
                return LerTexto(loja, FMTID_IdApp, 5);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (loja != null)
                {
                    Marshal.ReleaseComObject(loja);
                }
            }
        }
    }
}
