using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Aro.Nativo;
using Microsoft.Win32.SafeHandles;

namespace Aro.Barra
{
    // Esconde a barra de tarefas do Windows e, sobretudo, volta sempre a po-la.
    //
    // A barra do Windows volta quando:
    //  - se desliga a barra do Aro, se sai do Aro ou se termina a sessao;
    //  - o Aro falha ou e fechado a forca: um ajudante (o mesmo Aro.exe com "--vigia") fica a espera
    //    que o Aro acabe e repoe tudo. Esta parado, nao gasta CPU;
    //  - se nem o ajudante la estiver: na proxima vez que o Aro abrir com a barra desligada
    //    (o ficheiro "barra-windows.txt" guarda como a barra estava antes).
    public static class BarraWindows
    {
        public const string ArgumentoVigia = "--vigia";
        private const string NomeSinal = "Local\\Aro_BarraReposta";

        private static bool escondida = false;
        private static IntPtr gancho = IntPtr.Zero;
        private static Win32.WinEventDelegate procEventos;   // guardado para o GC nao o apagar
        private static EventWaitHandle sinalReposta;




        // Metodos:
        //------------------------------------------------------------------

        private static string Ficheiro
        {
            get { return Path.Combine(Registo.Pasta, "barra-windows.txt"); }
        }

        private static IntPtr Janela
        {
            get { return Win32.FindWindow("Shell_TrayWnd", null); }
        }

        // ocuparEcra = true: as janelas maximizadas usam o ecra todo.
        // false: continuam a parar por cima do sitio da barra.
        public static void Esconder(bool ocuparEcra)
        {
            IntPtr barra = Janela;
            if (barra == IntPtr.Zero)
            {
                Registo.Escrever("Aviso: nao encontrei a barra de tarefas do Windows");
                return;
            }
            try
            {
                // guardar como estava ANTES de mexer (se ja houver ficheiro, o Aro falhou da ultima
                // vez e o que la esta e que e o verdadeiro)
                if (File.Exists(Ficheiro) == false)
                {
                    File.WriteAllText(Ficheiro, LerEstado(barra).ToString());
                }
                if (LigarVigia() == false)
                {
                    // sem o ajudante nao ha garantia de a barra voltar: nao a esconder
                    Registo.Escrever("Aviso: o ajudante nao arrancou; a barra do Windows fica visivel");
                    Mostrar();
                    return;
                }

                escondida = true;
                int estado = LerEstado(barra);
                int novo = ocuparEcra ? (estado | Win32.ABS_AUTOHIDE) : (estado & ~Win32.ABS_AUTOHIDE);
                if (novo != estado)
                {
                    MudarEstado(barra, novo);
                }
                Win32.ShowWindow(barra, Win32.SW_HIDE);
                VigiarAparecer(barra);
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "BarraWindows.Esconder");
                Mostrar();
            }
        }

        // Poe a barra do Windows como estava antes de o Aro mexer nela
        public static void Mostrar()
        {
            escondida = false;
            if (gancho != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(gancho);
                gancho = IntPtr.Zero;
            }
            Repor();
            if (sinalReposta != null)
            {
                // o ajudante ja nao e preciso
                sinalReposta.Set();
                sinalReposta.Dispose();
                sinalReposta = null;
            }
        }

        // Mostra a barra do Windows por uns momentos (para usar os icones escondidos)
        public static void Espreitar(bool ver)
        {
            if (File.Exists(Ficheiro) == false)
            {
                return;
            }
            escondida = ver == false;
            Win32.ShowWindow(Janela, ver ? Win32.SW_SHOWNOACTIVATE : Win32.SW_HIDE);
        }

        // Confirma que continua escondida (o Explorador as vezes volta a mostra-la)
        public static void Confirmar()
        {
            if (escondida == false)
            {
                return;
            }
            IntPtr barra = Janela;
            if (barra != IntPtr.Zero && Win32.IsWindowVisible(barra) == true)
            {
                Win32.ShowWindow(barra, Win32.SW_HIDE);
            }
        }

        // So usa o ficheiro e funcoes do Windows: tambem corre no ajudante, sem o resto do Aro
        private static void Repor()
        {
            try
            {
                if (File.Exists(Ficheiro) == false)
                {
                    return;
                }
                int estado;
                int.TryParse(File.ReadAllText(Ficheiro), out estado);
                IntPtr barra = Janela;
                if (barra == IntPtr.Zero)
                {
                    // o Explorador esta a reiniciar: dar-lhe tempo
                    for (int i = 0; i < 20 && barra == IntPtr.Zero; i++)
                    {
                        Thread.Sleep(250);
                        barra = Janela;
                    }
                }
                if (barra != IntPtr.Zero)
                {
                    Win32.ShowWindow(barra, Win32.SW_SHOWNOACTIVATE);
                    MudarEstado(barra, estado);
                    File.Delete(Ficheiro);
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "BarraWindows.Repor");
            }
        }

        private static int LerEstado(IntPtr barra)
        {
            Win32.APPBARDATA d = Dados(barra);
            return Win32.SHAppBarMessage(Win32.ABM_GETSTATE, ref d).ToInt32();
        }

        private static void MudarEstado(IntPtr barra, int estado)
        {
            Win32.APPBARDATA d = Dados(barra);
            d.lParam = new IntPtr(estado);
            Win32.SHAppBarMessage(Win32.ABM_SETSTATE, ref d);
        }

        private static Win32.APPBARDATA Dados(IntPtr barra)
        {
            Win32.APPBARDATA d = new Win32.APPBARDATA();
            d.cbSize = Marshal.SizeOf(typeof(Win32.APPBARDATA));
            d.hWnd = barra;
            return d;
        }

        // O Explorador volta a mostrar a barra em certas alturas (ex.: tecla do Windows).
        // O Windows avisa-nos e escondemo-la logo, sem andar a espreitar de tempos a tempos.
        private static void VigiarAparecer(IntPtr barra)
        {
            if (gancho != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(gancho);
            }
            uint pid;
            Win32.GetWindowThreadProcessId(barra, out pid);
            procEventos = (g, tipo, hwnd, idObjeto, idFilho, t, tempo) =>
            {
                if (idObjeto == 0 && hwnd == Janela)
                {
                    Confirmar();
                }
            };
            gancho = Win32.SetWinEventHook(Win32.EVENT_OBJECT_SHOW, Win32.EVENT_OBJECT_SHOW, IntPtr.Zero,
                procEventos, pid, 0, Win32.WINEVENT_OUTOFCONTEXT);
        }




        //Ajudante (outro Aro.exe, muito pequeno)
        //------------------------------------------------------------------

        private static bool LigarVigia()
        {
            if (sinalReposta != null)
            {
                return true;
            }
            EventWaitHandle sinal = new EventWaitHandle(false, EventResetMode.ManualReset, NomeSinal);
            sinal.Reset();
            ProcessStartInfo psi = new ProcessStartInfo(Util.CaminhoExe, ArgumentoVigia + " " + Util.IdProcesso);
            psi.UseShellExecute = false;
            Process p = Process.Start(psi);
            if (p == null)
            {
                sinal.Dispose();
                return false;
            }
            p.Dispose();
            sinalReposta = sinal;
            return true;
        }

        // Corre no ajudante: espera que o Aro acabe ou que avise que ja repos a barra
        public static void Vigiar(string idDoAro)
        {
            try
            {
                uint id;
                if (uint.TryParse(idDoAro, out id) == false)
                {
                    return;
                }
                using (EventWaitHandle sinal = new EventWaitHandle(false, EventResetMode.ManualReset, NomeSinal))
                using (ManualResetEvent aro = new ManualResetEvent(false))
                {
                    IntPtr processo = Win32.OpenProcess(Win32.SYNCHRONIZE, false, id);
                    if (processo != IntPtr.Zero)
                    {
                        aro.SafeWaitHandle = new SafeWaitHandle(processo, true);
                        Win32.SetProcessWorkingSetSize(Win32.GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
                        if (WaitHandle.WaitAny(new WaitHandle[] { sinal, aro }) == 0)
                        {
                            return;
                        }
                    }
                    // o Aro ja nao esta aberto e nao avisou: falhou ou foi fechado a forca
                    if (File.Exists(Ficheiro) == true)
                    {
                        Registo.Escrever("O Aro fechou sem avisar: barra do Windows reposta pelo ajudante");
                        Repor();
                    }
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "BarraWindows.Vigiar");
            }
        }
    }
}
