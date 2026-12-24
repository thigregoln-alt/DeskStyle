using System;
using System.Collections.Generic;
using System.Windows.Threading;
using Aro.Janelas;
using Aro.Nativo;

namespace Aro.Barra
{
    // Os avisos do Windows de que a barra precisa: janelas que abrem e fecham, a que esta a frente,
    // se esta maximizada ou em ecra inteiro. Nada corre de tempos a tempos: so quando algo muda.
    public partial class JanelaBarra
    {
        private bool coberta = false;           // janela maximizada a frente (e a barra esconde-se)
        private bool ecraInteiro = false;       // jogo ou video em ecra inteiro
        private bool aEspreitar = false;        // a barra do Windows esta visivel por uns momentos
        private IntPtr janelaDaFrente = IntPtr.Zero;    // a ultima janela de app a frente (ou zero = area de trabalho)

        private Win32.WinEventDelegate procEventos;     // guardado para o GC nao o apagar
        private IntPtr ganchoFrente = IntPtr.Zero;
        private IntPtr ganchoMinimizar = IntPtr.Zero;
        private IntPtr ganchoMexer = IntPtr.Zero;
        private uint appMexer = 0;                      // processo que o ganchoMexer ouve

        private DispatcherTimer esperaLista;
        private DispatcherTimer esperaCobertura;
        private DispatcherTimer vigiaEspreitar;




        // Metodos:
        //------------------------------------------------------------------

        private void LigarAvisos()
        {
            // varios avisos seguidos contam como um so
            esperaLista = new DispatcherTimer();
            esperaLista.Interval = TimeSpan.FromMilliseconds(120);
            esperaLista.Tick += (o, e) =>
            {
                esperaLista.Stop();
                // uma janela acabada de nascer passa para a frente ainda invisivel e nao conta como app: ver outra vez
                IntPtr frente = Win32.GetForegroundWindow();
                if (frente != janelaDaFrente)
                {
                    AoMudarFrente(frente);
                }
                AtualizarApps();
            };
            esperaCobertura = new DispatcherTimer();
            esperaCobertura.Interval = TimeSpan.FromMilliseconds(60);
            esperaCobertura.Tick += (o, e) =>
            {
                esperaCobertura.Stop();
                AtualizarCobertura();
            };

            procEventos = AoEvento;
            uint flags = Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS;
            ganchoFrente = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, procEventos, 0, 0, flags);
            ganchoMinimizar = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_MINIMIZESTART, Win32.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, procEventos, 0, 0, flags);
            if (Win32.RegisterShellHookWindow(hwnd) == false)
            {
                Registo.Escrever("Aviso: RegisterShellHookWindow falhou; a barra so ve janelas novas quando vem para a frente");
            }
            AoMudarFrente(Win32.GetForegroundWindow());
        }

        private void DesligarAvisos()
        {
            Win32.DeregisterShellHookWindow(hwnd);
            foreach (IntPtr g in new IntPtr[] { ganchoFrente, ganchoMinimizar, ganchoMexer })
            {
                if (g != IntPtr.Zero)
                {
                    Win32.UnhookWinEvent(g);
                }
            }
            foreach (DispatcherTimer t in new DispatcherTimer[] { esperaLista, esperaCobertura, vigiaEspreitar, esperaEtiqueta, esperaRevelar, esperaLargar })
            {
                if (t != null)
                {
                    t.Stop();
                }
            }
        }

        private void PedirLista()
        {
            // (sem recomecar a contagem: com muitos avisos seguidos a lista tem de se atualizar na mesma)
            if (esperaLista.IsEnabled == false)
            {
                esperaLista.Start();
            }
        }

        private void AoEvento(IntPtr gancho, uint tipo, IntPtr h, int idObjeto, int idFilho, uint thread, uint tempo)
        {
            if (idObjeto != 0 || h == IntPtr.Zero)
            {
                return;
            }
            if (tipo == Win32.EVENT_SYSTEM_FOREGROUND)
            {
                AoMudarFrente(h);
                PedirLista();
            }
            else if (tipo == Win32.EVENT_OBJECT_LOCATIONCHANGE)
            {
                if (h == janelaDaFrente && esperaCobertura.IsEnabled == false)
                {
                    esperaCobertura.Start();
                }
            }
            else
            {
                PedirLista();
                esperaCobertura.Start();
            }
            fundo.Acordar();
        }

        private IntPtr AoReceberMensagem(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool tratado)
        {
            if (msg == Win32.WM_MOUSEACTIVATE)
            {
                // clicar na barra nunca tira o foco a janela da frente
                tratado = true;
                return new IntPtr(Win32.MA_NOACTIVATE);
            }
            else if (msg == Win32.WM_DISPLAYCHANGE || msg == Win32.WM_DPICHANGED)
            {
                // outra resolucao ou escala: esperar que o Windows acabe de arrumar tudo
                reposicionar.Stop();
                reposicionar.Start();
            }
            else if (msg == Win32.WM_POWERBROADCAST && wParam.ToInt32() == Win32.PBT_APMPOWERSTATUSCHANGE)
            {
                estado.LerBateria();
                AoMudarEstado();
            }
            else if (mensagemShell != 0 && msg == (int)mensagemShell)
            {
                AoAvisoShell(wParam.ToInt32() & 0xFFFF, lParam);
            }
            else if (mensagemBarraCriada != 0 && msg == (int)mensagemBarraCriada)
            {
                // o Explorador reiniciou e criou uma barra nova: esconde-la tambem
                BarraWindows.Esconder(Definicoes.Atual.BarraEsconder);
                Win32.RegisterShellHookWindow(hwnd);
                reposicionar.Stop();
                reposicionar.Start();
            }
            return IntPtr.Zero;
        }

        private void AoAvisoShell(int codigo, IntPtr janela)
        {
            if (codigo == Win32.HSHELL_FLASH)
            {
                PedirAtencao(janela);
            }
            else if (codigo == Win32.HSHELL_WINDOWCREATED || codigo == Win32.HSHELL_WINDOWDESTROYED || codigo == Win32.HSHELL_WINDOWREPLACED
                || codigo == Win32.HSHELL_WINDOWACTIVATED || codigo == Win32.HSHELL_RUDEAPPACTIVATED || codigo == Win32.HSHELL_REDRAW)
            {
                PedirLista();
                esperaCobertura.Start();
            }
        }

        private void AoMudarFrente(IntPtr h)
        {
            BarraWindows.Confirmar();
            if (EhAreaDeTrabalho(h) == true)
            {
                janelaDaFrente = IntPtr.Zero;
            }
            else if (ListaJanelas.EhJanelaDeApp(h) == true)
            {
                janelaDaFrente = h;
            }
            // (menu Iniciar, paineis do Windows, janelas do Aro: fica como estava)
            SeguirJanela(janelaDaFrente);
            AtualizarCobertura();
            MarcarAppAtiva();
            SubirAoTopo();
        }

        private static bool EhAreaDeTrabalho(IntPtr h)
        {
            string classe = Win32.LerClasse(h);
            return "Progman".Equals(classe) || "WorkerW".Equals(classe) || "#32769".Equals(classe);
        }

        // Saber quando a janela da frente e maximizada ou muda de tamanho.
        // So se ouve a app dessa janela (ouvir o PC inteiro seria trabalho a toa).
        private void SeguirJanela(IntPtr h)
        {
            uint pid = 0;
            if (h != IntPtr.Zero)
            {
                Win32.GetWindowThreadProcessId(h, out pid);
            }
            if (pid == appMexer)
            {
                return;
            }
            if (ganchoMexer != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(ganchoMexer);
                ganchoMexer = IntPtr.Zero;
            }
            appMexer = pid;
            if (pid != 0)
            {
                ganchoMexer = Win32.SetWinEventHook(Win32.EVENT_OBJECT_LOCATIONCHANGE, Win32.EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero,
                    procEventos, pid, 0, Win32.WINEVENT_OUTOFCONTEXT);
            }
        }

        // A janela da frente esta por cima do sitio da barra?
        private void AtualizarCobertura()
        {
            bool cobre = false;
            bool inteiro = false;
            IntPtr h = janelaDaFrente;
            if (h != IntPtr.Zero && Win32.IsWindow(h) == true && Win32.IsWindowVisible(h) == true && Win32.IsIconic(h) == false
                && Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST) == hMonitor)
            {
                Win32.RECT r;
                Win32.GetWindowRect(h, out r);
                bool tapaTudo = r.Left <= monitor.Left && r.Top <= monitor.Top && r.Right >= monitor.Right && r.Bottom >= monitor.Bottom;
                bool exata = r.Left == monitor.Left && r.Top == monitor.Top && r.Right == monitor.Right && r.Bottom == monitor.Bottom;
                if (Win32.IsZoomed(h) == false)
                {
                    inteiro = tapaTudo;
                }
                else
                {
                    // maximizada sem barra de titulo e a medida exata do monitor: e ecra inteiro
                    // (uma janela maximizada normal sai uns pixeis para fora do ecra)
                    long estilo = Win32.GetWindowLongPtr(h, Win32.GWL_STYLE).ToInt64();
                    inteiro = exata == true && (estilo & Win32.WS_CAPTION) != Win32.WS_CAPTION;
                    cobre = inteiro == false && Definicoes.Atual.BarraEsconder == true;
                }
            }
            if (cobre == coberta && inteiro == ecraInteiro)
            {
                return;
            }
            coberta = cobre;
            ecraInteiro = inteiro;
            revelada = false;
            AtualizarVisibilidade();
        }




        //Icones escondidos (a seta)
        //------------------------------------------------------------------

        // Os icones escondidos vivem dentro da barra do Windows. A seta mostra-a por uns momentos,
        // abre a lista deles e, quando se sai de la, a barra do Aro volta.
        private void EspreitarBarraWindows()
        {
            if (aEspreitar == true)
            {
                return;
            }
            aEspreitar = true;
            AtualizarVisibilidade();
            BarraWindows.Espreitar(true);

            int passo = 0;
            int fora = 0;
            vigiaEspreitar = new DispatcherTimer();
            vigiaEspreitar.Interval = TimeSpan.FromMilliseconds(250);
            vigiaEspreitar.Tick += (o, e) =>
            {
                passo++;
                IntPtr frente = Win32.GetForegroundWindow();
                if (passo == 1)
                {
                    // Win + B: o foco vai para a seta da barra do Windows
                    Win32.PremirWinMais(Win32.VK_B);
                    return;
                }
                if (passo == 2)
                {
                    // Enter abre a lista. So se o foco la estiver mesmo (senao ia parar a outra app)
                    if ("Shell_TrayWnd".Equals(Win32.LerClasse(frente)))
                    {
                        Win32.PremirTecla(Win32.VK_RETURN);
                    }
                    return;
                }
                fora = NaBarraWindows(frente) || RatoNaBarraWindows() ? 0 : fora + 1;
                if (fora >= 4)
                {
                    vigiaEspreitar.Stop();
                    aEspreitar = false;
                    BarraWindows.Espreitar(false);
                    AtualizarVisibilidade();
                }
            };
            vigiaEspreitar.Start();
        }

        private static bool NaBarraWindows(IntPtr h)
        {
            string classe = Win32.LerClasse(h);
            return "Shell_TrayWnd".Equals(classe) || "NotifyIconOverflowWindow".Equals(classe)
                || "TopLevelWindowForOverflowXamlIsland".Equals(classe);
        }

        private static bool RatoNaBarraWindows()
        {
            Win32.POINT p;
            Win32.GetCursorPos(out p);
            return NaBarraWindows(Win32.GetAncestor(Win32.WindowFromPoint(p), Win32.GA_ROOT));
        }
    }
}
