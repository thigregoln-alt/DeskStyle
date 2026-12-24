using System;
using System.Diagnostics;
using System.IO;
using Aro.Nativo;

namespace Aro.Janelas
{
    // Coisas que o anel faz as janelas e apps: trazer para a frente, abrir, fechar.
    public static class Acoes
    {
        // Traz uma janela para a frente (e tira-a de minimizada)
        public static void Ativar(IntPtr hwnd)
        {
            if (Win32.IsWindow(hwnd) == false)
            {
                return;
            }

            // se a janela tem uma caixa de dialogo aberta, e essa que vem para a frente (igual ao Alt + Tab)
            IntPtr popup = Win32.GetLastActivePopup(hwnd);
            if (popup != IntPtr.Zero && popup != hwnd && Win32.IsWindowVisible(popup) == true)
            {
                hwnd = popup;
            }

            if (Win32.IsIconic(hwnd) == true)
            {
                Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
            }

            if (ForcarFrente(hwnd) == false)
            {
                Registo.Escrever("Aviso: o Windows recusou trazer a janela para a frente (" + Win32.LerTitulo(hwnd) + ")");
            }
        }

        // Traz uma janela para a frente e da-lhe o foco, mesmo quando o Windows nao quer.
        // O Windows so deixa mudar a janela da frente ao programa que mexeu no teclado/rato
        // por ultimo. Por isso vamos tentando, do mais "limpo" para o mais forte:
        //  1) carregar numa tecla que nao existe (nao faz nada, mas passamos a ser "o ultimo")
        //  2) o truque do Alt (como fazem outros programas tipo AutoHotkey)
        //  3) ligar a nossa thread a da janela que esta a frente
        //  4) se nada der: pelo menos por a janela por cima de todas (sem foco)
        public static bool ForcarFrente(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || Win32.IsWindow(hwnd) == false)
            {
                return false;
            }
            if (Win32.GetForegroundWindow() == hwnd)
            {
                return true;
            }

            // 1)
            Win32.PremirTecla(Win32.VK_FANTASMA);
            Win32.SetForegroundWindow(hwnd);
            if (Win32.GetForegroundWindow() == hwnd)
            {
                return true;
            }

            // 2) Alt em baixo, mudar a janela, outra tecla (para o Alt nao abrir menus) e Alt em cima.
            //    Se o utilizador esta a segurar o Alt (Alt + Q), nao o soltamos por ele.
            bool altSeguro = Win32.TeclaEmBaixo(Win32.VK_LMENU) == true || Win32.TeclaEmBaixo(Win32.VK_RMENU) == true;
            Win32.CarregarTecla(0x12, false);
            Win32.SetForegroundWindow(hwnd);
            Win32.PremirTecla(Win32.VK_FANTASMA);
            if (altSeguro == false)
            {
                Win32.CarregarTecla(0x12, true);
            }
            if (Win32.GetForegroundWindow() == hwnd)
            {
                return true;
            }

            // 3)
            IntPtr frente = Win32.GetForegroundWindow();
            uint pid;
            uint threadFrente = Win32.GetWindowThreadProcessId(frente, out pid);
            uint minhaThread = Win32.GetCurrentThreadId();
            if (threadFrente != 0 && threadFrente != minhaThread)
            {
                Win32.AttachThreadInput(minhaThread, threadFrente, true);
                Win32.BringWindowToTop(hwnd);
                Win32.SetForegroundWindow(hwnd);
                Win32.AttachThreadInput(minhaThread, threadFrente, false);
            }
            if (Win32.GetForegroundWindow() == hwnd)
            {
                return true;
            }

            // 4) sem foco, mas pelo menos visivel por cima das outras
            //    (por "sempre por cima" e tirar logo a seguir sobe a janela para o topo)
            if ((Win32.LerEstiloEx(hwnd) & Win32.WS_EX_TOPMOST) == 0)
            {
                uint flags = Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE;
                Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, flags);
                Win32.SetWindowPos(hwnd, Win32.HWND_NOTOPMOST, 0, 0, 0, 0, flags);
            }
            return false;
        }

        // Abre a app (ou uma janela nova dela)
        public static void Lancar(GrupoApp g)
        {
            try
            {
                if (g.Caminho != null && ListaJanelas.EhAppDaStore(g.Caminho) == false && File.Exists(g.Caminho))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(g.Caminho);
                    psi.UseShellExecute = true;
                    psi.WorkingDirectory = Path.GetDirectoryName(g.Caminho);
                    Process.Start(psi);
                }
                else if (g.Aumid != null)
                {
                    AbrirDaPastaDeApps(g.Aumid);
                }
                else
                {
                    Registo.Escrever("Nao sei como abrir: " + g.Nome);
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Lancar " + g.Nome);
            }
        }

        // Abre uma app pelo nome de analise da pasta de apps (funciona para todas as apps do menu Iniciar)
        public static void AbrirDaPastaDeApps(string analise)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + analise);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "AbrirDaPastaDeApps " + analise);
            }
        }

        // Abre um programa, um link (https://...) ou um "ms-settings:" etc.
        public static void Abrir(string oQue, string argumentos = null)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(oQue);
                if (argumentos != null)
                {
                    psi.Arguments = argumentos;
                }
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Abrir " + oQue);
            }
        }

        // Pede a janela para fechar (como carregar no X; a app pode perguntar se quer guardar)
        public static void FecharJanela(IntPtr hwnd)
        {
            Win32.PostMessage(hwnd, Win32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
