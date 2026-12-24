using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Media;
using Aro.Nativo;

namespace Aro.Janelas
{
    public class JanelaAberta
    {
        public IntPtr Hwnd;
        public string Titulo;
        public bool Minimizada;
    }

    // Uma app no anel. Pode ter varias janelas (ex.: 3 Exploradores = 1 grupo com 3 janelas).
    public class GrupoApp
    {
        public string Chave;      // o que junta as janelas (ID da app ou caminho do .exe)
        public string Nome;       // "Explorador de Ficheiros"
        public string Caminho;    // C:\Windows\explorer.exe
        public string Aumid;      // ID da app no Windows (para apps da Store)
        public bool Fixada;
        public ImageSource Icone;
        public List<JanelaAberta> Janelas = new List<JanelaAberta>();

        public bool Aberta
        {
            get { return Janelas.Count > 0; }
        }
    }

    // Lista as janelas abertas (as mesmas que o Alt + Tab mostraria) e junta-as por app.
    public static class ListaJanelas
    {
        private class InfoProcesso
        {
            public string Caminho;
            public string Nome;
        }

        // guardar por PID para nao ler o .exe de novo sempre que o anel abre
        private static Dictionary<uint, InfoProcesso> cacheProcessos = new Dictionary<uint, InfoProcesso>();
        private static Dictionary<string, string> cacheNomesApps = new Dictionary<string, string>();

        private static readonly uint meuPid = Util.IdProcesso;
        private static readonly object trinco = new object();




        // Metodos:
        //------------------------------------------------------------------

        // Grupos por ordem de uso (o primeiro e a app usada mais recentemente)
        public static List<GrupoApp> ObterGrupos()
        {
            lock (trinco)
            {
                return ObterGruposSemTrinco();
            }
        }

        private static List<GrupoApp> ObterGruposSemTrinco()
        {
            List<GrupoApp> grupos = new List<GrupoApp>();
            Dictionary<string, GrupoApp> porChave = new Dictionary<string, GrupoApp>(StringComparer.OrdinalIgnoreCase);

            // EnumWindows devolve as janelas de cima para baixo = da mais recente para a mais antiga
            Win32.EnumWindows((h, l) =>
            {
                try
                {
                    if (EntraNaLista(h) == false)
                    {
                        return true;
                    }

                    uint pid;
                    Win32.GetWindowThreadProcessId(h, out pid);
                    if (pid == meuPid)
                    {
                        return true;
                    }

                    GrupoApp novo = CriarGrupo(h, pid);
                    GrupoApp g;
                    if (porChave.TryGetValue(novo.Chave, out g) == false)
                    {
                        g = novo;
                        porChave[g.Chave] = g;
                        grupos.Add(g);
                    }

                    JanelaAberta j = new JanelaAberta();
                    j.Hwnd = h;
                    j.Titulo = Win32.LerTitulo(h);
                    j.Minimizada = Win32.IsIconic(h);
                    g.Janelas.Add(j);
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "ListaJanelas");
                }
                return true;
            }, IntPtr.Zero);

            return grupos;
        }

        // A app de uma janela (sem a lista de janelas). Chamar so com o trinco.
        private static GrupoApp CriarGrupo(IntPtr h, uint pid)
        {
            // Apps da Store vivem dentro do "ApplicationFrameHost.exe": procurar o processo verdadeiro
            InfoProcesso info = LerProcesso(pid);
            if (info.Caminho != null && info.Caminho.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                uint pidVerdadeiro = ProcessoDentroDoFrame(h, pid);
                if (pidVerdadeiro != 0)
                {
                    info = LerProcesso(pidVerdadeiro);
                }
            }

            string aumid = Shell.LerIdApp(h);
            string chave = aumid;
            if (chave == null)
            {
                chave = info.Caminho != null ? info.Caminho.ToLowerInvariant() : "pid:" + pid;
            }

            GrupoApp g = new GrupoApp();
            g.Chave = chave;
            g.Caminho = info.Caminho;
            g.Aumid = aumid;
            g.Nome = NomeDaApp(aumid, info);
            return g;
        }

        // A app de uma janela que apareceria no anel (ou null). Serve para ir carregando o icone.
        public static GrupoApp GrupoDaJanela(IntPtr h)
        {
            lock (trinco)
            {
                if (EhJanelaDeApp(h) == false)
                {
                    return null;
                }
                uint pid;
                Win32.GetWindowThreadProcessId(h, out pid);
                GrupoApp g = CriarGrupo(h, pid);
                JanelaAberta j = new JanelaAberta();
                j.Hwnd = h;
                g.Janelas.Add(j);
                return g;
            }
        }

        // true = e uma janela "de app" (das que o anel mostra), e nao e do Aro
        public static bool EhJanelaDeApp(IntPtr h)
        {
            if (h == IntPtr.Zero || Win32.IsWindow(h) == false)
            {
                return false;
            }
            uint pid;
            Win32.GetWindowThreadProcessId(h, out pid);
            if (pid == meuPid)
            {
                return false;
            }
            return EntraNaLista(h);
        }

        // As mesmas regras que o Alt + Tab usa para decidir que janelas mostrar
        private static bool EntraNaLista(IntPtr h)
        {
            if (Win32.IsWindowVisible(h) == false)
            {
                return false;
            }
            if (Win32.GetWindowTextLength(h) == 0)
            {
                return false;
            }
            // janelas "escondidas" pelo DWM: outras areas de trabalho virtuais, apps suspensas...
            if (Win32.EstaEscondidaPeloDwm(h) == true)
            {
                return false;
            }

            long ex = Win32.LerEstiloEx(h);
            bool appWindow = (ex & Win32.WS_EX_APPWINDOW) != 0;
            if ((ex & Win32.WS_EX_TOOLWINDOW) != 0 && appWindow == false)
            {
                return false;
            }
            if ((ex & Win32.WS_EX_NOACTIVATE) != 0 && appWindow == false)
            {
                return false;
            }
            IntPtr dono = Win32.GetWindow(h, Win32.GW_OWNER);
            if (dono != IntPtr.Zero && appWindow == false)
            {
                return false;
            }

            string classe = Win32.LerClasse(h);
            if ("Progman".Equals(classe) || "WorkerW".Equals(classe) || "Shell_TrayWnd".Equals(classe)
                || "Shell_SecondaryTrayWnd".Equals(classe) || "Windows.UI.Core.CoreWindow".Equals(classe))
            {
                return false;
            }
            return true;
        }

        private static InfoProcesso LerProcesso(uint pid)
        {
            InfoProcesso info;
            if (cacheProcessos.TryGetValue(pid, out info) == true)
            {
                return info;
            }

            info = new InfoProcesso();
            IntPtr p = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (p != IntPtr.Zero)
            {
                StringBuilder sb = new StringBuilder(1024);
                uint tamanho = (uint)sb.Capacity;
                if (Win32.QueryFullProcessImageName(p, 0, sb, ref tamanho) == true)
                {
                    info.Caminho = sb.ToString();
                }
                Win32.CloseHandle(p);
            }

            if (info.Caminho != null)
            {
                try
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(info.Caminho);
                    if (string.IsNullOrWhiteSpace(v.FileDescription) == false)
                    {
                        info.Nome = v.FileDescription.Trim();
                    }
                    else if (string.IsNullOrWhiteSpace(v.ProductName) == false)
                    {
                        info.Nome = v.ProductName.Trim();
                    }
                }
                catch
                {
                }
                if (info.Nome == null)
                {
                    info.Nome = Path.GetFileNameWithoutExtension(info.Caminho);
                }
            }
            else
            {
                info.Nome = "App";
            }

            // o cache nao pode crescer para sempre (os PIDs mudam)
            if (cacheProcessos.Count > 400)
            {
                cacheProcessos.Clear();
            }
            cacheProcessos[pid] = info;
            return info;
        }

        private static uint ProcessoDentroDoFrame(IntPtr frame, uint pidFrame)
        {
            uint encontrado = 0;
            Win32.EnumChildWindows(frame, (filho, l) =>
            {
                uint pid;
                Win32.GetWindowThreadProcessId(filho, out pid);
                if (pid != pidFrame)
                {
                    encontrado = pid;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return encontrado;
        }

        // Apps da Store: o nome vem da Shell. Apps normais: a descricao do .exe.
        private static string NomeDaApp(string aumid, InfoProcesso info)
        {
            if (aumid != null && EhAppDaStore(info.Caminho))
            {
                string nome;
                if (cacheNomesApps.TryGetValue(aumid, out nome) == false)
                {
                    nome = null;
                    IShellItem item;
                    if (Shell.SHCreateItemFromParsingName("shell:AppsFolder\\" + aumid, IntPtr.Zero, Shell.IID_IShellItem, out item) == 0 && item != null)
                    {
                        nome = Shell.LerNome(item, Shell.SIGDN_NORMALDISPLAY);
                        System.Runtime.InteropServices.Marshal.ReleaseComObject(item);
                    }
                    cacheNomesApps[aumid] = nome;
                }
                if (string.IsNullOrWhiteSpace(nome) == false)
                {
                    return nome;
                }
            }
            return info.Nome;
        }

        public static bool EhAppDaStore(string caminho)
        {
            if (caminho == null)
            {
                return true;
            }
            return caminho.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0
                || caminho.IndexOf("\\SystemApps\\", StringComparison.OrdinalIgnoreCase) >= 0
                || caminho.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
        }
    }
}
