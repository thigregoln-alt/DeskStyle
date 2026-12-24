using System;
using System.Collections.Generic;
using Aro.Nativo;

namespace Aro.Fundo
{
    // Descobre onde por a janela do fundo: por cima do papel de parede e por baixo dos icones.
    //
    // Ha duas arrumacoes, conforme o Windows:
    //  - Windows 11 24H2 e mais novos: tudo vive dentro da janela "Progman". Os icones (SHELLDLL_DefView)
    //    estao a frente e o papel de parede (WorkerW) atras. O fundo entra no meio e tem de ser uma janela
    //    em camadas (WS_EX_LAYERED), senao o Windows nao a mostra.
    //  - Windows 10 e 11 mais antigos: o papel de parede fica num "WorkerW" a parte e o fundo entra nele.
    public static class AreaTrabalho
    {
        private const int CriarWorkerW = 0x052C;

        // Onde por o fundo. pai = zero: o Explorador ainda nao esta pronto.
        // icones = a janela dos icones quando esta dentro do mesmo pai (senao zero).
        public static void Procurar(out IntPtr pai, out IntPtr icones, out bool camadas)
        {
            pai = IntPtr.Zero;
            icones = IntPtr.Zero;
            camadas = false;
            IntPtr progman = Win32.FindWindow("Progman", null);
            if (progman == IntPtr.Zero)
            {
                return;
            }
            camadas = (Win32.LerEstiloEx(progman) & Win32.WS_EX_NOREDIRECTIONBITMAP) != 0;
            if (camadas == true)
            {
                icones = Win32.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (icones != IntPtr.Zero && Win32.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null) == IntPtr.Zero)
                {
                    PedirWorkerW(progman);
                }
                pai = icones != IntPtr.Zero ? progman : IntPtr.Zero;
                return;
            }

            pai = WorkerWAntigo();
            if (pai == IntPtr.Zero)
            {
                PedirWorkerW(progman);
                pai = WorkerWAntigo();
            }
            if (pai == IntPtr.Zero)
            {
                // sem WorkerW: dentro do Progman, por baixo dos icones
                icones = Win32.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                pai = icones != IntPtr.Zero ? progman : IntPtr.Zero;
            }
        }

        // Pede ao Explorador para separar os icones do papel de parede
        // (e o que o proprio Windows faz quando anima a troca do papel de parede)
        private static void PedirWorkerW(IntPtr progman)
        {
            IntPtr r;
            Win32.SendMessageTimeout(progman, CriarWorkerW, new IntPtr(0xD), new IntPtr(0), Win32.SMTO_ABORTIFHUNG, 1000, out r);
            Win32.SendMessageTimeout(progman, CriarWorkerW, new IntPtr(0xD), new IntPtr(1), Win32.SMTO_ABORTIFHUNG, 1000, out r);
        }

        // O WorkerW certo e o que vem logo a seguir a janela que tem os icones
        private static IntPtr WorkerWAntigo()
        {
            IntPtr achado = IntPtr.Zero;
            Win32.EnumWindows((h, l) =>
            {
                if (Win32.FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    achado = Win32.FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                    return achado == IntPtr.Zero;
                }
                return true;
            }, IntPtr.Zero);
            return achado;
        }

        public static List<Win32.RECT> Monitores()
        {
            List<Win32.RECT> lista = new List<Win32.RECT>();
            Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr dc, ref Win32.RECT r, IntPtr l) =>
            {
                lista.Add(r);
                return true;
            }, IntPtr.Zero);
            return lista;
        }

        // Para cada monitor: ha uma janela que tapa o fundo todo?
        public static bool[] Tapados(List<Win32.RECT> monitores)
        {
            bool[] tapados = new bool[monitores.Count];
            Win32.EnumWindows((h, l) =>
            {
                if (Win32.IsWindowVisible(h) == false || Win32.IsIconic(h) == true)
                {
                    return true;
                }
                bool maximizada = Win32.IsZoomed(h);
                long estilo = Win32.LerEstiloEx(h);
                // janelas transparentes por cima de tudo (ex.: a da NVIDIA) deixam ver o fundo
                if (maximizada == false && (estilo & (Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_NOACTIVATE)) != 0)
                {
                    return true;
                }
                Win32.RECT r;
                if (Win32.DwmGetWindowAttribute(h, Win32.DWMWA_EXTENDED_FRAME_BOUNDS, out r, 16) != 0)
                {
                    Win32.GetWindowRect(h, out r);
                }
                for (int i = 0; i < monitores.Count; i++)
                {
                    if (tapados[i] == true || Tapa(r, monitores[i], maximizada) == false)
                    {
                        continue;
                    }
                    uint pid;
                    Win32.GetWindowThreadProcessId(h, out pid);
                    string classe = Win32.LerClasse(h);
                    if (pid != Util.IdProcesso && "Progman".Equals(classe) == false && "WorkerW".Equals(classe) == false
                        && Win32.EstaEscondidaPeloDwm(h) == false)
                    {
                        tapados[i] = true;
                    }
                }
                return true;
            }, IntPtr.Zero);
            return tapados;
        }

        private static bool Tapa(Win32.RECT r, Win32.RECT monitor, bool maximizada)
        {
            if (maximizada == true)
            {
                // uma janela maximizada pode deixar livre so o sitio da barra de tarefas
                int x = (r.Left + r.Right) / 2;
                int y = (r.Top + r.Bottom) / 2;
                return x >= monitor.Left && x < monitor.Right && y >= monitor.Top && y < monitor.Bottom;
            }
            return r.Left <= monitor.Left && r.Top <= monitor.Top && r.Right >= monitor.Right && r.Bottom >= monitor.Bottom;
        }
    }
}
