using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Aro.Nativo;

namespace Aro.Teclado
{
    // Abre o anel com o atalho escolhido.
    //
    // Alt + Q (o predefinido) e uma "tecla de atalho" registada no Windows (RegisterHotKey):
    // o Windows avisa-nos so quando se carrega em Alt + Q, nao gasta nada
    // e continua a funcionar depois de bloquear ou desligar o ecra. O soltar do Alt e visto
    // pela janela do anel (estado real da tecla).
    //
    // Os outros atalhos (Alt + Tab, Ctrl + ...) precisam de ouvir o teclado do Windows inteiro
    // (hook de baixo nivel): so nesses o hook e instalado.
    //
    // Atalhos com Alt (funcionam como o Alt + Tab original):
    //   Alt + Q (ou Alt + Tab)  -> abre o anel (ja com a app anterior escolhida)
    //   Q / Tab outra vez       -> passa para a app seguinte (com Shift volta para tras)
    //   soltar o Alt            -> abre a app escolhida
    //   Esc                     -> fecha sem escolher nada
    //
    // Atalhos Ctrl + Alt / Ctrl + Win / Ctrl + Shift (como na primeira versao):
    //   segurar as duas teclas  -> abre o anel
    //   apontar com o rato (ou Tab / setas) e soltar -> abre a app
    //   soltar sem escolher nada -> o anel fica aberto para usar com cliques
    //   carregar noutra tecla   -> era um atalho de outra app: o anel fecha e a tecla segue
    //
    // O hook corre na mesma thread da janela do anel (como na versao 2.0).
    // Importante: o Windows so deixa trazer janelas para a frente a quem "recebeu" a ultima
    // tecla. Com o hook noutra thread, a janela do anel deixava de ter essa permissao
    // (o anel nao aparecia por cima e as apps nao vinham para a frente).
    //
    // Cuidados:
    //  - So conta o Alt da ESQUERDA. O AltGr (teclado portugues) e Ctrl + Alt da direita,
    //    e AltGr + Q escreve "@": isso nunca pode abrir o anel.
    //  - As teclas que usamos sao "engolidas": nao chegam a outras apps.
    public class AtalhoTeclado
    {
        public event Action<bool> Abrir;        // bool = para tras (Shift)
        public event Action<bool> Avancar;      // bool = para tras
        public event Action Soltar;
        public event Action Cancelar;
        public event Action<int, int, bool> OutraTecla;   // (vk, scan, estendida)

        // A janela do anel atualiza isto
        public volatile bool AnelAberto = false;
        public IntPtr HwndAnel = IntPtr.Zero;

        // true enquanto as teclas do atalho estao seguras depois de abrir o anel
        public volatile bool Segurando = false;

        private IntPtr gancho = IntPtr.Zero;
        private Win32.LowLevelKeyboardProc procGuardado; // guardado para o GC nao o apagar

        // teclas de atalho registadas no Windows (so no Alt + Q)
        private bool teclasRegistadas = false;
        private const int IdAltQ = 1;
        private const int IdShiftAltQ = 2;
        private Dispatcher despachante;

        // estado das teclas modificadoras
        private volatile bool altEsquerdo = false;
        private volatile bool shift = false;
        private volatile bool ctrl = false;
        private volatile bool win = false;

        // teclas engolidas ao carregar: o "soltar" delas tambem e engolido
        private HashSet<int> engolidas = new HashSet<int>();

        // atalhos Ctrl + ...
        private volatile bool combinacaoLimpa = false;
        private volatile bool jaAbriu = false;
        private int pedidoAbrir = 0;

        private const int VK_TAB = 0x09;
        private const int VK_ENTER = 0x0D;
        private const int VK_ESCAPE = 0x1B;
        private const int VK_ESPACO = 0x20;
        private const int VK_ESQUERDA = 0x25;
        private const int VK_CIMA = 0x26;
        private const int VK_DIREITA = 0x27;
        private const int VK_BAIXO = 0x28;
        private const int VK_Q = 0x51;




        //Constructor
        //------------------------------------------------------------------

        public AtalhoTeclado()
        {
            despachante = Dispatcher.CurrentDispatcher;
        }




        // Metodos:
        //------------------------------------------------------------------

        // Liga o atalho escolhido nas definicoes (precisa da janela do anel: HwndAnel)
        public void Instalar()
        {
            Remover();
            if ("AltQ".Equals(Definicoes.Atual.Atalho) && HwndAnel != IntPtr.Zero)
            {
                bool ok = Win32.RegisterHotKey(HwndAnel, IdAltQ, Win32.MOD_ALT, (uint)VK_Q);
                if (ok == true)
                {
                    // Alt + Shift + Q (para tras). Se falhar nao faz mal.
                    Win32.RegisterHotKey(HwndAnel, IdShiftAltQ, Win32.MOD_ALT | Win32.MOD_SHIFT, (uint)VK_Q);
                    teclasRegistadas = true;
                    return;
                }
                Registo.Escrever("Aviso: outro programa ja usa o Alt + Q (codigo " + Marshal.GetLastWin32Error() + "); a ouvir o teclado em vez disso");
            }
            InstalarGancho();
        }

        private void InstalarGancho()
        {
            procGuardado = ProcGancho;
            gancho = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, procGuardado, Win32.GetModuleHandle(null), 0);
            if (gancho == IntPtr.Zero)
            {
                Registo.Escrever("ERRO: nao foi possivel instalar o hook do teclado (codigo " + Marshal.GetLastWin32Error() + ")");
            }
        }

        public void Remover()
        {
            if (teclasRegistadas == true)
            {
                Win32.UnregisterHotKey(HwndAnel, IdAltQ);
                Win32.UnregisterHotKey(HwndAnel, IdShiftAltQ);
                teclasRegistadas = false;
            }
            if (gancho != IntPtr.Zero)
            {
                Win32.UnhookWindowsHookEx(gancho);
                gancho = IntPtr.Zero;
            }
        }

        // true = esta a ouvir o teclado inteiro (atalhos Alt + Tab e Ctrl + ...)
        public bool UsaHook
        {
            get { return gancho != IntPtr.Zero; }
        }

        // O Windows avisou que se carregou numa tecla de atalho nossa (WM_HOTKEY)
        public void AoTeclaDeAtalho(int id)
        {
            if (id != IdAltQ && id != IdShiftAltQ)
            {
                return;
            }
            bool paraTras = id == IdShiftAltQ;
            // "gastar" o Alt: sem isto, ao soltar, a janela da frente abria o menu dela
            // (e Alt + Shift sozinhos mudavam o idioma do teclado)
            Win32.PremirTecla(Win32.VK_FANTASMA);
            if (Segurando == false)
            {
                Segurando = true;
                if (AnelAberto == true)
                {
                    EnviarAvancar(paraTras);
                }
                else
                {
                    Enviar(() =>
                    {
                        if (Abrir != null)
                        {
                            Abrir(paraTras);
                        }
                    });
                }
            }
            else
            {
                // segurar o Q repete (como no Alt + Tab)
                EnviarAvancar(paraTras);
            }
        }

        // Le o estado real das teclas modificadoras
        private void SincronizarModificadoras()
        {
            altEsquerdo = Win32.TeclaEmBaixo(Win32.VK_LMENU);
            ctrl = Win32.TeclaEmBaixo(Win32.VK_LCONTROL) || Win32.TeclaEmBaixo(Win32.VK_RCONTROL);
            shift = Win32.TeclaEmBaixo(Win32.VK_LSHIFT) || Win32.TeclaEmBaixo(Win32.VK_RSHIFT);
            win = Win32.TeclaEmBaixo(Win32.VK_LWIN) || Win32.TeclaEmBaixo(Win32.VK_RWIN);
        }

        // Esquecer tudo o que estava a meio e voltar a instalar o hook.
        // Chamado quando o ecra e desbloqueado, quando o PC acorda e de tempos a tempos:
        // o Windows pode tirar o hook sem avisar (se alguma vez demorarmos a responder),
        // e assim o atalho volta sempre a funcionar sozinho.
        public void Recomecar()
        {
            Segurando = false;
            combinacaoLimpa = false;
            jaAbriu = false;
            Interlocked.Increment(ref pedidoAbrir);
            engolidas.Clear();
            SincronizarModificadoras();
            Remover();
            Instalar();
        }

        // Nome bonito do atalho atual (para mostrar ao utilizador)
        public static string NomeAtalho()
        {
            return NomeDe(Definicoes.Atual.Atalho);
        }

        public static string NomeDe(string atalho)
        {
            if ("AltTab".Equals(atalho))
            {
                return "Alt + Tab";
            }
            if ("CtrlAlt".Equals(atalho))
            {
                return "Ctrl + Alt";
            }
            if ("CtrlWin".Equals(atalho))
            {
                return "Ctrl + Win";
            }
            if ("CtrlShift".Equals(atalho))
            {
                return "Ctrl + Shift";
            }
            return "Alt + Q";
        }

        // true = as teclas do atalho estao mesmo carregadas agora (estado real do teclado)
        public bool TeclasSeguras()
        {
            string a = Definicoes.Atual.Atalho;
            bool ctrlReal = Win32.TeclaEmBaixo(Win32.VK_LCONTROL) || Win32.TeclaEmBaixo(Win32.VK_RCONTROL);
            if ("CtrlAlt".Equals(a))
            {
                return ctrlReal && Win32.TeclaEmBaixo(Win32.VK_LMENU);
            }
            if ("CtrlWin".Equals(a))
            {
                return ctrlReal && (Win32.TeclaEmBaixo(Win32.VK_LWIN) || Win32.TeclaEmBaixo(Win32.VK_RWIN));
            }
            if ("CtrlShift".Equals(a))
            {
                return ctrlReal && Win32.TeclaEmBaixo(0x10);
            }
            if (teclasRegistadas == true)
            {
                // Alt + Q registado no Windows: conta qualquer Alt (0x12)
                // (o AltGr + Q nao chega aqui, porque e Ctrl + Alt + Q)
                return Win32.TeclaEmBaixo(0x12);
            }
            return Win32.TeclaEmBaixo(Win32.VK_LMENU);
        }

        private IntPtr ProcGancho(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    Win32.KBDLLHOOKSTRUCT k = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);
                    // teclas "fingidas" (enviadas por programas, incluindo o nosso) nao contam
                    if ((k.flags & Win32.LLKHF_INJECTED) == 0)
                    {
                        int msg = wParam.ToInt32();
                        bool baixo = msg == Win32.WM_KEYDOWN || msg == Win32.WM_SYSKEYDOWN;
                        bool cima = msg == Win32.WM_KEYUP || msg == Win32.WM_SYSKEYUP;
                        if ((baixo == true || cima == true) && Tratar(k, baixo) == true)
                        {
                            // engolir: a tecla nao chega a nenhuma janela
                            return new IntPtr(1);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "ProcGancho");
                }
            }
            return Win32.CallNextHookEx(gancho, nCode, wParam, lParam);
        }

        // Devolve true se a tecla deve ser engolida
        private bool Tratar(Win32.KBDLLHOOKSTRUCT k, bool baixo)
        {
            int vk = (int)k.vkCode;

            // Ctrl "falso" que o AltGr envia junto: ignorar
            if (vk == Win32.VK_LCONTROL && (k.scanCode & 0x200) != 0)
            {
                return false;
            }

            // o "soltar" de uma tecla que engolimos tambem e engolido
            if (baixo == false && engolidas.Remove(vk) == true)
            {
                return true;
            }

            // Confirmar as teclas modificadoras com o estado REAL do teclado.
            // O hook nao ve as teclas soltas no ecra de bloqueio (Win + L), no Ctrl + Alt + Del
            // nem em janelas de administrador. Sem isto, depois de Win + L o Aro achava que
            // o Win continuava carregado e o Alt + Q deixava de funcionar ate reiniciar.
            // (Para a tecla deste evento o Windows ainda tem o estado de antes, que e o que queremos.)
            SincronizarModificadoras();

            string atalho = Definicoes.Atual.Atalho;
            bool comAlt = "AltQ".Equals(atalho) || "AltTab".Equals(atalho);

            bool eAlt = vk == Win32.VK_LMENU;
            bool eCtrl = vk == Win32.VK_LCONTROL || vk == Win32.VK_RCONTROL || vk == 0x11;
            bool eShift = vk == Win32.VK_LSHIFT || vk == Win32.VK_RSHIFT || vk == 0x10;
            bool eWin = vk == Win32.VK_LWIN || vk == Win32.VK_RWIN;
            if (eAlt == true || eCtrl == true || eShift == true || eWin == true)
            {
                if (comAlt == true)
                {
                    TratarModificadoraAlt(eAlt, eCtrl, eShift, eWin, baixo);
                }
                else
                {
                    TratarModificadoraCtrl(atalho, eAlt, eCtrl, eShift, eWin, baixo);
                }
                return false;
            }

            if (comAlt == true)
            {
                return TratarTeclaAlt(atalho, vk, baixo);
            }
            return TratarTeclaCtrl(atalho, k, baixo);
        }




        //Alt + Q / Alt + Tab
        //------------------------------------------------------------------

        private void TratarModificadoraAlt(bool eAlt, bool eCtrl, bool eShift, bool eWin, bool baixo)
        {
            if (eAlt == true)
            {
                altEsquerdo = baixo;
                if (baixo == false && Segurando == true)
                {
                    Segurando = false;
                    Enviar(() =>
                    {
                        if (Soltar != null)
                        {
                            Soltar();
                        }
                    });
                }
            }
            else if (eShift == true)
            {
                shift = baixo;
            }
            else if (eCtrl == true)
            {
                ctrl = baixo;
            }
            else
            {
                win = baixo;
            }
        }

        private bool TratarTeclaAlt(string atalho, int vk, bool baixo)
        {
            if (baixo == false)
            {
                return false;
            }

            // Esc com o anel aberto: fecha sem escolher nada.
            // (Se a janela do anel tem o foco e o Alt nao esta seguro, deixamos o anel tratar,
            //  porque na pesquisa o Esc tem outro significado.)
            if (vk == VK_ESCAPE && AnelAberto == true)
            {
                bool nossaJanela = HwndAnel != IntPtr.Zero && Win32.GetForegroundWindow() == HwndAnel;
                if (nossaJanela == false || altEsquerdo == true)
                {
                    Segurando = false;
                    engolidas.Add(vk);
                    Enviar(() =>
                    {
                        if (Cancelar != null)
                        {
                            Cancelar();
                        }
                    });
                    return true;
                }
                return false;
            }

            int principal = "AltTab".Equals(atalho) ? VK_TAB : VK_Q;
            bool ePrincipal = vk == principal;
            // com o anel aberto pelo atalho, o Q e o Tab passam os dois para a seguinte
            // (assim o Alt + Tab do Windows nunca aparece por cima do anel)
            bool eCiclo = ePrincipal || ((vk == VK_TAB || vk == VK_Q) && Segurando == true && AnelAberto == true);
            if (eCiclo == false)
            {
                return false;
            }

            if (altEsquerdo == false || ctrl == true || win == true)
            {
                return false;
            }

            engolidas.Add(vk);
            bool paraTras = shift;
            if (Segurando == false)
            {
                Segurando = true;
                // "gastar" o Alt: sem isto, ao soltar, o Windows abria o menu da janela
                Win32.PremirTecla(Win32.VK_FANTASMA);
                if (AnelAberto == true)
                {
                    EnviarAvancar(paraTras);
                }
                else
                {
                    Enviar(() =>
                    {
                        if (Abrir != null)
                        {
                            Abrir(paraTras);
                        }
                    });
                }
            }
            else
            {
                if (paraTras == true)
                {
                    // Alt + Shift sozinhos mudam o idioma do teclado: "gastar" outra vez
                    Win32.PremirTecla(Win32.VK_FANTASMA);
                }
                // segurar a tecla repete (como no Alt + Tab)
                EnviarAvancar(paraTras);
            }
            return true;
        }




        //Ctrl + Alt / Ctrl + Win / Ctrl + Shift (segurar e soltar)
        //------------------------------------------------------------------

        // As duas teclas do atalho estao em baixo? (pelo que o hook viu)
        private bool ParEmBaixo(string atalho)
        {
            return ctrl == true && SegundaEmBaixo(atalho) == true;
        }

        private bool SegundaEmBaixo(string atalho)
        {
            if ("CtrlWin".Equals(atalho))
            {
                return win;
            }
            if ("CtrlShift".Equals(atalho))
            {
                return shift;
            }
            return altEsquerdo;
        }

        private bool EhSegunda(string atalho, bool eAlt, bool eShift, bool eWin)
        {
            if ("CtrlWin".Equals(atalho))
            {
                return eWin;
            }
            if ("CtrlShift".Equals(atalho))
            {
                return eShift;
            }
            return eAlt;
        }

        private void TratarModificadoraCtrl(string atalho, bool eAlt, bool eCtrl, bool eShift, bool eWin, bool baixo)
        {
            bool doAtalho = eCtrl == true || EhSegunda(atalho, eAlt, eShift, eWin) == true;
            bool antesAlguma = ctrl == true || SegundaEmBaixo(atalho) == true;

            if (eAlt == true)
            {
                altEsquerdo = baixo;
            }
            else if (eShift == true)
            {
                shift = baixo;
            }
            else if (eCtrl == true)
            {
                ctrl = baixo;
            }
            else
            {
                win = baixo;
            }

            if (doAtalho == false)
            {
                // outra modificadora junto (ex.: Ctrl + Alt + Shift): era outro atalho
                if (baixo == true && antesAlguma == true && jaAbriu == false)
                {
                    combinacaoLimpa = false;
                    Interlocked.Increment(ref pedidoAbrir);
                }
                return;
            }

            if (baixo == true)
            {
                // comecar uma combinacao nova quando nenhuma das duas estava em baixo
                if (antesAlguma == false)
                {
                    combinacaoLimpa = true;
                    jaAbriu = false;
                }
                if (ParEmBaixo(atalho) == true && combinacaoLimpa == true && jaAbriu == false)
                {
                    PedirAbertura(atalho);
                }
            }
            else
            {
                Interlocked.Increment(ref pedidoAbrir);
                if (Segurando == true)
                {
                    Segurando = false;
                    Enviar(() =>
                    {
                        if (Soltar != null)
                        {
                            Soltar();
                        }
                    });
                }
            }
        }

        // Espera um bocadinho (AtrasoAbrir) e abre se as teclas continuarem seguras e "limpas"
        private void PedirAbertura(string atalho)
        {
            int id = Interlocked.Increment(ref pedidoAbrir);
            int atraso = Definicoes.Atual.AtrasoAbrir;
            if (atraso <= 0)
            {
                AbrirCombinacao();
                return;
            }
            Enviar(() =>
            {
                DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Send);
                t.Interval = TimeSpan.FromMilliseconds(atraso);
                t.Tick += (o, e) =>
                {
                    t.Stop();
                    if (id == pedidoAbrir && combinacaoLimpa == true && jaAbriu == false && TeclasSeguras() == true)
                    {
                        AbrirCombinacao();
                    }
                };
                t.Start();
            });
        }

        private void AbrirCombinacao()
        {
            jaAbriu = true;
            Segurando = true;
            // "gastar" o Alt / Win: sem isto, ao soltar, o Windows abria o menu da janela
            // (Alt) ou o menu Iniciar (Win)
            Win32.PremirTecla(Win32.VK_FANTASMA);
            if (AnelAberto == true)
            {
                return;
            }
            Enviar(() =>
            {
                if (Abrir != null)
                {
                    Abrir(false);
                }
            });
        }

        private bool TratarTeclaCtrl(string atalho, Win32.KBDLLHOOKSTRUCT k, bool baixo)
        {
            if (baixo == false)
            {
                return false;
            }
            int vk = (int)k.vkCode;

            // outra tecla junto com o atalho antes de o anel abrir = era outro atalho
            if (jaAbriu == false)
            {
                if (ctrl == true || SegundaEmBaixo(atalho) == true)
                {
                    combinacaoLimpa = false;
                    Interlocked.Increment(ref pedidoAbrir);
                }
                if (vk == VK_ESCAPE && AnelAberto == true)
                {
                    engolidas.Add(vk);
                    Enviar(() =>
                    {
                        if (Cancelar != null)
                        {
                            Cancelar();
                        }
                    });
                    return true;
                }
                return false;
            }

            if (AnelAberto == false || Segurando == false)
            {
                // anel aberto com cliques (ja soltaste as teclas): o Esc fecha
                if (vk == VK_ESCAPE && AnelAberto == true && (HwndAnel == IntPtr.Zero || Win32.GetForegroundWindow() != HwndAnel))
                {
                    engolidas.Add(vk);
                    Enviar(() =>
                    {
                        if (Cancelar != null)
                        {
                            Cancelar();
                        }
                    });
                    return true;
                }
                return false;
            }

            // anel aberto e as teclas ainda seguras
            if (vk == VK_ESCAPE)
            {
                Segurando = false;
                engolidas.Add(vk);
                Enviar(() =>
                {
                    if (Cancelar != null)
                    {
                        Cancelar();
                    }
                });
                return true;
            }
            if (vk == VK_TAB || vk == VK_Q || vk == VK_DIREITA || vk == VK_ESQUERDA)
            {
                bool paraTras = vk == VK_ESQUERDA || (shift == true && "CtrlShift".Equals(atalho) == false && vk != VK_DIREITA);
                engolidas.Add(vk);
                EnviarAvancar(paraTras);
                return true;
            }
            if (vk == VK_CIMA || vk == VK_BAIXO || vk == VK_ENTER || vk == VK_ESPACO)
            {
                // estas a janela do anel trata (escolher janelas, abrir)
                return false;
            }

            // carregou noutra tecla (ex.: Ctrl + Alt + T): era um atalho de uma app.
            // O anel fecha e a tecla segue para la.
            Segurando = false;
            engolidas.Add(vk);
            int scan = (int)k.scanCode;
            bool estendida = (k.flags & 0x01) != 0;
            Enviar(() =>
            {
                if (OutraTecla != null)
                {
                    OutraTecla(vk, scan, estendida);
                }
            });
            return true;
        }




        //Utilidades
        //------------------------------------------------------------------

        private void EnviarAvancar(bool paraTras)
        {
            Enviar(() =>
            {
                if (Avancar != null)
                {
                    Avancar(paraTras);
                }
            });
        }

        // Corre logo a seguir (o hook tem de responder depressa ao Windows)
        private void Enviar(Action a)
        {
            despachante.BeginInvoke(DispatcherPriority.Send, a);
        }
    }
}
