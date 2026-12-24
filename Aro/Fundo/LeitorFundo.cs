using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Aro.Nativo;

namespace Aro.Fundo
{
    // Poe o video atras dos icones da area de trabalho, em todos os monitores.
    //
    // Corre numa thread so dele: a janela fica dentro do Explorador, e assim, se o Explorador
    // encravar, o anel e a barra nao encravam com ele.
    //
    // Para gastar pouco:
    //  - para com uma janela maximizada ou um jogo por cima, com o ecra desligado ou bloqueado
    //    e com a poupanca de bateria do Windows ligada;
    //  - num monitor tapado nao se desenha, mesmo que o outro esteja a mostrar o video;
    //  - ao fim de um minuto parado, larga o video da memoria (fica a ultima imagem).
    public class LeitorFundo
    {
        private const string Classe = "Aro_Fundo";
        private const int EsperaVer = 1000;             // de quanto em quanto tempo confirma que esta tudo no sitio
        private const int EsperaLargar = 60000;
        private const int EsperaImagem = 15000;
        private const int MaximoFalhas = 5;

        private static Win32.WndProc procJanela;        // guardado para o GC nao o apagar
        private static bool classeRegistada = false;

        private readonly string ficheiro;
        private readonly Action<string, bool> avisar;
        private readonly AutoResetEvent acordar = new AutoResetEvent(false);
        private Thread trabalhador;
        private volatile bool acabou = false;
        private volatile bool ecraAtivo = true;

        // so da thread do fundo
        private MotorVideo motor;
        private readonly List<TelaVideo> telas = new List<TelaVideo>();
        private List<Win32.RECT> monitores = new List<Win32.RECT>();
        private IntPtr pai = IntPtr.Zero;
        private IntPtr icones = IntPtr.Zero;
        private bool camadas = false;
        private bool aTocar = false;
        private bool verJa = true;
        private double posicao = 0;
        private int paradoDesde = 0;
        private int ultimaImagem = 0;
        private int falhas = 0;
        private int ultimaFalha = 0;
        private string estado = "";
        private Win32.WinEventDelegate procEventos;     // guardado para o GC nao o apagar




        //Constructor
        //------------------------------------------------------------------

        // avisar = recebe o estado (texto para as definicoes, e se e um problema), noutra thread
        public LeitorFundo(string ficheiro, Action<string, bool> avisar)
        {
            this.ficheiro = ficheiro;
            this.avisar = avisar;
        }




        // Metodos:
        //------------------------------------------------------------------

        public string Ficheiro
        {
            get { return ficheiro; }
        }

        public void Ligar(bool ecra)
        {
            ecraAtivo = ecra;
            trabalhador = new Thread(Trabalhar);
            trabalhador.IsBackground = true;
            trabalhador.Name = "Aro - fundo animado";
            trabalhador.SetApartmentState(ApartmentState.MTA);
            trabalhador.Start();
        }

        public void MudarEcra(bool ativo)
        {
            ecraAtivo = ativo;
            acordar.Set();
        }

        // Tira o video e deixa o papel de parede do Windows como estava
        public void Desligar()
        {
            acabou = true;
            acordar.Set();
            if (trabalhador.Join(3000) == false)
            {
                Registo.Escrever("Aviso: o fundo animado demorou a fechar");
            }
        }

        private void Avisar(string novo, bool problema = false)
        {
            if (novo.Equals(estado) == false)
            {
                estado = novo;
                avisar(novo, problema);
            }
        }

        private void Trabalhar()
        {
            IntPtr ganchoFrente = IntPtr.Zero;
            IntPtr ganchoMinimizar = IntPtr.Zero;
            try
            {
                procEventos = (g, tipo, h, idObjeto, idFilho, t, tempo) => verJa = true;
                ganchoFrente = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero,
                    procEventos, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
                ganchoMinimizar = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_MINIMIZESTART, Win32.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero,
                    procEventos, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);

                while (acabou == false)
                {
                    try
                    {
                        Volta();
                    }
                    catch (Exception ex)
                    {
                        // ex.: a placa grafica reiniciou, ou o Explorador fechou a meio: montar tudo outra vez
                        Registo.Erro(ex, "LeitorFundo");
                        Desmontar();
                        if (ContarFalha() == false)
                        {
                            Avisar("O fundo parou por causa de um erro. Vê o registo em Sobre", true);
                            break;
                        }
                        acordar.WaitOne(2000);
                    }
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "LeitorFundo");
            }
            finally
            {
                foreach (IntPtr g in new IntPtr[] { ganchoFrente, ganchoMinimizar })
                {
                    if (g != IntPtr.Zero)
                    {
                        Win32.UnhookWinEvent(g);
                    }
                }
                Desmontar();
                // pedir ao Windows para voltar a pintar o papel de parede dele
                Win32.SystemParametersInfo(Win32.SPI_SETDESKWALLPAPER, 0, null, 0);
            }
        }

        // false = falhou demasiadas vezes seguidas
        private bool ContarFalha()
        {
            int agora = Environment.TickCount;
            if (unchecked(agora - ultimaFalha) > 5 * 60 * 1000)
            {
                falhas = 0;
            }
            ultimaFalha = agora;
            falhas++;
            return falhas < MaximoFalhas;
        }

        private int ultimaVez = 0;

        private void Volta()
        {
            BombearMensagens();
            int agora = Environment.TickCount;
            if (verJa == true || unchecked(agora - ultimaVez) >= EsperaVer)
            {
                verJa = false;
                ultimaVez = agora;
                Verificar();
            }
            if (acabou == true)
            {
                return;
            }

            if (motor != null && motor.Erro != 0)
            {
                Avisar("O Windows não consegue abrir este vídeo. Experimenta um MP4 (H.264)", true);
                Desmontar();
                acabou = true;
                return;
            }
            if (aTocar == false)
            {
                Esperar(EsperaVer);
                return;
            }

            if (motor.TemImagem() == true)
            {
                foreach (TelaVideo t in telas)
                {
                    // (uma janela tapada recebe na mesma a primeira imagem)
                    if (t.Tapada == true && t.ComImagem == true)
                    {
                        continue;
                    }
                    bool primeira = t.ComImagem == false;
                    motor.Desenhar(t);
                    if (primeira == true)
                    {
                        // so aparece quando ja tem imagem: assim nunca se ve um ecra preto
                        Win32.ShowWindow(t.Janela, Win32.SW_SHOWNOACTIVATE);
                        Registo.Escrever("Fundo animado: a tocar num ecra de " + t.Largura + "x" + t.Altura);
                    }
                }
                ultimaImagem = Environment.TickCount;
                Avisar("A tocar");
            }
            else if (unchecked(Environment.TickCount - ultimaImagem) > EsperaImagem)
            {
                Avisar("O vídeo não está a dar imagem. Experimenta um MP4 (H.264)", true);
            }

            // esperar pelo proximo desenho do ecra (o ritmo do monitor)
            int antes = Environment.TickCount;
            if (Win32.DwmFlush() != 0)
            {
                Esperar(15);
            }
            else if (unchecked(Environment.TickCount - antes) == 0)
            {
                Thread.Sleep(1);
            }
        }

        // Dorme ate haver um aviso, uma mensagem para as janelas ou passar o tempo
        private void Esperar(int ms)
        {
            IntPtr[] sinais = { acordar.SafeWaitHandle.DangerousGetHandle() };
            uint r = Win32.MsgWaitForMultipleObjects(1, sinais, false, (uint)ms, Win32.QS_ALLINPUT);
            if (r == 0)
            {
                verJa = true;
            }
        }

        private void BombearMensagens()
        {
            Win32.MSG m;
            while (Win32.PeekMessage(out m, IntPtr.Zero, 0, 0, 1) == true)
            {
                Win32.TranslateMessage(ref m);
                Win32.DispatchMessage(ref m);
            }
        }




        //Confirmar que esta tudo no sitio
        //------------------------------------------------------------------

        private void Verificar()
        {
            bool ativo = ecraAtivo;
            if (ativo == true && Montado() == false)
            {
                DesmontarTelas();
                Montar();
            }
            if (telas.Count == 0)
            {
                aTocar = false;
                return;
            }

            // o que se ve?
            bool algumVisivel = false;
            if (ativo == true)
            {
                bool[] tapados = AreaTrabalho.Tapados(monitores);
                for (int i = 0; i < telas.Count; i++)
                {
                    telas[i].Tapada = tapados[i];
                    algumVisivel |= tapados[i] == false || telas[i].ComImagem == false;
                }
                PorNoSitio();
            }

            bool poupar = PoupancaLigada();
            bool tocar = algumVisivel == true && poupar == false;
            if (tocar == true)
            {
                if (motor.Aberto == false)
                {
                    motor.Abrir(ficheiro, posicao);
                }
                if (aTocar == false)
                {
                    ultimaImagem = Environment.TickCount;
                }
                motor.Tocar(true);
            }
            else
            {
                if (aTocar == true || paradoDesde == 0)
                {
                    paradoDesde = Environment.TickCount;
                }
                if (motor.Aberto == true)
                {
                    motor.Tocar(false);
                    if (unchecked(Environment.TickCount - paradoDesde) > EsperaLargar)
                    {
                        posicao = motor.Posicao;
                        motor.Fechar();
                    }
                }
                Avisar(poupar == true ? "Em pausa: a poupança de bateria está ligada" : "Em pausa: ninguém está a ver o fundo");
            }
            aTocar = tocar;
        }

        private static bool PoupancaLigada()
        {
            Win32.SYSTEM_POWER_STATUS s;
            return Win32.GetSystemPowerStatus(out s) == true && s.SystemStatusFlag == 1;
        }

        // As janelas ainda existem, dentro da mesma area de trabalho e com os mesmos monitores?
        private bool Montado()
        {
            if (telas.Count == 0 || Win32.IsWindow(pai) == false)
            {
                return false;
            }
            if (icones != IntPtr.Zero && Win32.IsWindow(icones) == false)
            {
                return false;
            }
            foreach (TelaVideo t in telas)
            {
                if (Win32.IsWindow(t.Janela) == false)
                {
                    return false;
                }
            }
            List<Win32.RECT> agora = AreaTrabalho.Monitores();
            if (agora.Count != monitores.Count)
            {
                return false;
            }
            for (int i = 0; i < agora.Count; i++)
            {
                if (agora[i].Equals(monitores[i]) == false)
                {
                    return false;
                }
            }
            return true;
        }

        private void Montar()
        {
            AreaTrabalho.Procurar(out pai, out icones, out camadas);
            if (pai == IntPtr.Zero)
            {
                // (ao ligar o PC, o Aro pode abrir antes do Explorador)
                Avisar("À espera da área de trabalho do Windows...");
                return;
            }
            if (motor == null)
            {
                MotorVideo novo = new MotorVideo();
                try
                {
                    novo.LigarPlaca();
                }
                catch
                {
                    novo.Dispose();
                    throw;
                }
                motor = novo;
            }
            RegistarClasse();
            monitores = AreaTrabalho.Monitores();
            foreach (Win32.RECT m in monitores)
            {
                TelaVideo t = new TelaVideo();
                t.Largura = m.Largura;
                t.Altura = m.Altura;
                telas.Add(t);
                t.Janela = CriarJanela(m);
                motor.LigarTela(t);
            }
            PorNoSitio();
            Registo.Escrever("Fundo animado: " + telas.Count + " monitor(es), " + (camadas ? "area de trabalho nova (24H2)" : "area de trabalho antiga"));
        }

        private IntPtr CriarJanela(Win32.RECT m)
        {
            long estiloEx = Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TRANSPARENT | (camadas ? Win32.WS_EX_LAYERED : 0);
            Win32.POINT p = new Win32.POINT();
            p.X = m.Left;
            p.Y = m.Top;
            Win32.ScreenToClient(pai, ref p);
            IntPtr h = Win32.CreateWindowEx((uint)estiloEx, Classe, "", Win32.WS_CHILD | Win32.WS_CLIPSIBLINGS | (uint)Win32.WS_DISABLED,
                p.X, p.Y, m.Largura, m.Altura, pai, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (h == IntPtr.Zero)
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "CreateWindowEx (fundo)");
            }
            if (camadas == true)
            {
                Win32.SetLayeredWindowAttributes(h, 0, 255, Win32.LWA_ALPHA);
            }
            return h;
        }

        // Logo por baixo dos icones. O Explorador as vezes volta a por o papel de parede por cima.
        private void PorNoSitio()
        {
            if (icones == IntPtr.Zero)
            {
                return;
            }
            IntPtr acima = icones;
            foreach (TelaVideo t in telas)
            {
                if (Win32.GetWindow(acima, Win32.GW_HWNDNEXT) != t.Janela)
                {
                    Win32.SetWindowPos(t.Janela, acima, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
                }
                acima = t.Janela;
            }
        }

        private static void RegistarClasse()
        {
            if (classeRegistada == true)
            {
                return;
            }
            procJanela = (h, msg, w, l) =>
            {
                if (msg == Win32.WM_ERASEBKGND)
                {
                    // nao pintar por cima do video
                    return new IntPtr(1);
                }
                return Win32.DefWindowProc(h, msg, w, l);
            };
            Win32.WNDCLASS c = new Win32.WNDCLASS();
            c.lpfnWndProc = Marshal.GetFunctionPointerForDelegate(procJanela);
            c.lpszClassName = Classe;
            if (Win32.RegisterClass(ref c) == 0)
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "RegisterClass (fundo)");
            }
            classeRegistada = true;
        }

        private void DesmontarTelas()
        {
            foreach (TelaVideo t in telas)
            {
                MotorVideo.DesligarTela(t);
                if (t.Janela != IntPtr.Zero)
                {
                    Win32.DestroyWindow(t.Janela);
                }
            }
            telas.Clear();
        }

        private void Desmontar()
        {
            aTocar = false;
            DesmontarTelas();
            if (motor != null)
            {
                motor.Dispose();
                motor = null;
            }
        }
    }
}
