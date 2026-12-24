using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Aro.Animacao;
using Aro.Janelas;
using Aro.Media;
using Aro.Nativo;
using Aro.Pesquisa;
using Aro.Teclado;
using Aro.Vidro;

namespace Aro.Interface
{
    // A janela do anel. Este ficheiro tem o "nucleo":
    // abrir / fechar, o ciclo de animacao (um passo por frame), o rato e o teclado.
    //
    // Os outros pedacos estao nos ficheiros JanelaAnel.*.cs:
    //   Selecao.cs    -> o que esta escolhido (rato e teclado ao mesmo tempo) e o que acontece ao soltar
    //   Previsoes.cs  -> cartoes com as janelas de cada app (ao vivo ou fotografia)
    //   Barra.cs      -> barra por baixo do anel (pesquisa, ferramentas, personalizar, musica)
    //   Pesquisa.cs   -> a caixa de pesquisa
    //   Extras.cs     -> menu do botao direito, conta-gotas e avisos
    //
    // O anel (vidro + icones + bolha liquida) e desenhado pelo AnelVisual.
    public partial class JanelaAnel : Window
    {
        // Modos
        private const int ModoFechado = 0;
        private const int ModoSegurar = 1;     // a segurar o Alt: ao soltar, abre o que esta escolhido
        private const int ModoFixo = 2;        // fica aberto: escolhe-se com cliques
        private const int ModoPesquisa = 3;
        private const int ModoContaGotas = 4;
        private const int ModoAviso = 5;
        private int modo = ModoFechado;

        private IntPtr hwnd;
        private AtalhoTeclado atalho;
        private IntPtr janelaAnterior = IntPtr.Zero;
        private Win32.RECT monitor;
        private double escala = 1;          // pixeis por DIP
        private double larguraDip = 1;
        private double alturaDip = 1;
        private CapturaEcra captura;

        private double s = 1;               // fator de tamanho
        private Point centro;               // centro do anel (DIP)
        private AnelVisual anel;

        // rato
        private Point rato;
        private Point ratoInicial;
        private bool ratoAtivo = false;     // so depois de mexer o rato e que ele escolhe coisas

        // vidro: todos os paineis que precisam da foto do ecra
        private List<PainelVidro> paineis = new List<PainelVidro>();

        // grupos de janelas abertas (para a pesquisa e para o anel)
        private List<GrupoApp> grupos = new List<GrupoApp>();

        // animacao
        private bool aDesenhar = false;
        private TimeSpan ultimoTempo = TimeSpan.Zero;
        private int framesAteMostrar = 0;
        private bool visivel = false;
        private double tempoAberto = 0;
        private bool aFechar = false;
        private bool aEsconder = false;
        private bool restaurarAoFechar = false;
        private Mola escurecerMola = new Mola(0, 900, 60);

        // abertura "a fingir" no arranque, invisivel, so para o primeiro Alt + Q ja ser rapido
        private bool aquecendo = false;
        // o utilizador ja escolheu alguma coisa (tecla, rato ou roda) desde que o anel abriu
        private bool escolhaFeita = false;
        private double tempoSemFoco = 0;
        private DispatcherTimer limparMemoria;

        // camadas
        private Canvas camadaPrevisoes;
        private Canvas camadaBarra;

        // so o App fecha esta janela de verdade (Alt + F4 nao a pode fechar)
        public bool PodeFechar = false;




        //Constructor
        //------------------------------------------------------------------

        public JanelaAnel(AtalhoTeclado atalho)
        {
            InitializeComponent();
            this.atalho = atalho;

            this.Deactivated += AoPerderFoco;
            this.PreviewKeyDown += AoCarregarTecla;
            this.PreviewTextInput += AoEscreverTexto;
            this.MouseLeftButtonUp += AoClicar;
            this.MouseRightButtonUp += AoClicarDireito;
            this.MouseDown += AoClicarMeio;
            this.PreviewMouseWheel += AoRodar;
            ControloMedia.Mudou += AoMudarMedia;
        }

        // Cria a janela uma vez (escondida). Fica sempre "aberta" mas invisivel,
        // assim abrir o anel e instantaneo.
        public void Preparar()
        {
            WindowInteropHelper wih = new WindowInteropHelper(this);
            hwnd = wih.EnsureHandle();
            atalho.HwndAnel = hwnd;

            // nao aparecer no Alt + Tab, nao receber cliques enquanto esta escondida
            Win32.MudarEstiloEx(hwnd, Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TRANSPARENT, Win32.WS_EX_APPWINDOW);
            Win32.MudarAtributoDwm(hwnd, Win32.DWMWA_TRANSITIONS_FORCEDISABLED, 1);
            Win32.MudarAtributoDwm(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, 1);
            Win32.MudarAtributoDwm(hwnd, Win32.DWMWA_BORDER_COLOR, unchecked((int)0xFFFFFFFE));
            Win32.EsconderComDwm(hwnd, true);

            this.Show();
            // escondida: pequenina e fora de todos os monitores (nunca apanha cliques)
            Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, -32000, -32000, 1, 1, Win32.SWP_NOACTIVATE);

            // saber quando o ecra e bloqueado/desbloqueado e quando o PC suspende/acorda
            HwndSource fonte = HwndSource.FromHwnd(hwnd);
            if (fonte != null)
            {
                fonte.AddHook(AoReceberMensagem);
            }
            Win32.WTSRegisterSessionNotification(hwnd, Win32.NOTIFY_FOR_THIS_SESSION);
            Guid ecra = Win32.GUID_CONSOLE_DISPLAY_STATE;
            Win32.RegisterPowerSettingNotification(hwnd, ref ecra, 0);

            // vigia (so nos atalhos que ouvem o teclado inteiro: Alt + Tab e Ctrl + ...):
            // de 2 em 2 minutos, com o anel fechado e sem teclas carregadas, volta a instalar
            // o hook. O Windows pode tira-lo sem avisar e assim nunca fica morto mais do que isto.
            // (O Alt + Q usa uma tecla de atalho do Windows e nao precisa disto.)
            DispatcherTimer vigia = new DispatcherTimer(DispatcherPriority.Background);
            vigia.Interval = TimeSpan.FromMinutes(2);
            vigia.Tick += (o, e) =>
            {
                if (atalho.UsaHook == true && modo == ModoFechado && atalho.Segurando == false && Win32.AlgumaModificadoraEmBaixo() == false)
                {
                    atalho.Recomecar();
                }
            };
            vigia.Start();
        }

        // Mensagens do Windows para a janela do anel: ecra bloqueado/desbloqueado, suspender/acordar
        private IntPtr AoReceberMensagem(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool tratado)
        {
            try
            {
                if (msg == Win32.WM_HOTKEY)
                {
                    atalho.AoTeclaDeAtalho(wParam.ToInt32());
                    tratado = true;
                }
                else if (msg == Win32.WM_WTSSESSION_CHANGE)
                {
                    int evento = wParam.ToInt32();
                    if (evento == Win32.WTS_SESSION_LOCK)
                    {
                        App.MudarEcraAtivo(false);
                        FecharDepois();
                    }
                    else if (evento == Win32.WTS_SESSION_UNLOCK || evento == Win32.WTS_CONSOLE_CONNECT
                        || evento == Win32.WTS_REMOTE_CONNECT || evento == Win32.WTS_SESSION_LOGON)
                    {
                        App.MudarEcraAtivo(true);
                        ReporAtalhoDepois("ecra desbloqueado");
                    }
                }
                else if (msg == Win32.WM_POWERBROADCAST)
                {
                    int evento = wParam.ToInt32();
                    if (evento == Win32.PBT_APMSUSPEND)
                    {
                        App.MudarEcraAtivo(false);
                        FecharDepois();
                    }
                    else if (evento == Win32.PBT_APMRESUMEAUTOMATIC || evento == Win32.PBT_APMRESUMESUSPEND)
                    {
                        App.MudarEcraAtivo(true);
                        ReporAtalhoDepois("o PC acordou");
                    }
                    else if (evento == Win32.PBT_POWERSETTINGCHANGE && lParam != IntPtr.Zero)
                    {
                        // POWERBROADCAST_SETTING: Guid (16 bytes), tamanho (4), dados (4)
                        Guid qual = (Guid)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(Guid));
                        if (qual == Win32.GUID_CONSOLE_DISPLAY_STATE)
                        {
                            int estado = System.Runtime.InteropServices.Marshal.ReadInt32(lParam, 20);
                            if (estado == 0)
                            {
                                // ecra desligou: o anel nao pode ficar aberto a gastar
                                App.MudarEcraAtivo(false);
                                FecharDepois();
                            }
                            else if (estado == 1)
                            {
                                App.MudarEcraAtivo(true);
                                ReporAtalhoDepois("ecra ligado");
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "AoReceberMensagem");
            }
            return IntPtr.Zero;
        }

        private void FecharDepois()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (modo != ModoFechado)
                {
                    Esconder(false);
                }
                atalho.Segurando = false;
            }));
        }

        // Depois de desbloquear: esquecer as teclas "presas" e voltar a instalar o hook.
        // Faz-se agora e outra vez 3 segundos depois (o Windows ainda esta a acabar de desbloquear).
        private void ReporAtalhoDepois(string motivo)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                Registo.Escrever("Atalho reposto (" + motivo + ")");
                if (modo == ModoFechado)
                {
                    atalho.Recomecar();
                }
                DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Background);
                t.Interval = TimeSpan.FromSeconds(3);
                t.Tick += (o, e) =>
                {
                    t.Stop();
                    if (modo == ModoFechado && atalho.Segurando == false)
                    {
                        atalho.Recomecar();
                    }
                };
                t.Start();
            }));
        }

        public bool EstaAberto
        {
            get { return modo != ModoFechado; }
        }

        // Alt + F4 com o anel aberto: so fecha o anel, nao a janela
        protected override void OnClosing(CancelEventArgs e)
        {
            if (PodeFechar == false)
            {
                e.Cancel = true;
                Fechar(false, true);
                return;
            }
            base.OnClosing(e);
        }




        //Entradas do atalho (Alt + Q)
        //------------------------------------------------------------------

        public void AbrirPeloAtalho(bool paraTras)
        {
            TerminarAquecimento();
            if (modo != ModoFechado)
            {
                AvancarPeloAtalho(paraTras);
                return;
            }
            // Sempre "a segurar": se o Alt ja foi solto, o aviso de "soltou" ja esta na fila
            // e faz a troca rapida (sem o anel chegar a aparecer), como no Alt + Tab.
            Abrir(ModoSegurar, paraTras);
        }

        // Q outra vez (com o Alt seguro): app seguinte
        public void AvancarPeloAtalho(bool paraTras)
        {
            TerminarAquecimento();
            if (modo == ModoFechado)
            {
                Abrir(ModoSegurar, paraTras);
                return;
            }
            if (modo == ModoFixo || modo == ModoSegurar)
            {
                modo = ModoSegurar;
                MoverSelecao(paraTras ? -1 : 1);
            }
        }

        // Soltou as teclas: abre o que esta escolhido (mesmo que o anel ainda nem tenha aparecido)
        public void AoSoltarAtalho()
        {
            if (modo != ModoSegurar)
            {
                return;
            }
            if (Definicoes.Atual.AtalhoComAlt == false && escolhaFeita == false)
            {
                // Ctrl + ...: soltar sem escolher nada deixa o anel aberto, para usar com cliques
                MudarParaFixo();
                return;
            }
            Executar(alvoAtual, true);
        }

        // Ctrl + Alt + outra tecla com o anel aberto: era um atalho de uma app.
        // Fecha o anel, devolve o foco e manda a tecla para la.
        public void AoOutraTecla(int vk, int scan, bool estendida)
        {
            if (modo != ModoFechado)
            {
                Esconder(true);
            }
            Win32.ReenviarTecla(vk, scan, estendida);
        }

        public void CancelarPeloAtalho()
        {
            if (modo != ModoFechado)
            {
                Fechar(true, true);
            }
        }

        // Abrir em modo fixo (pelo icone da bandeja ou pelo botao "Testar")
        public void AbrirFixo()
        {
            TerminarAquecimento();
            if (modo == ModoFechado && atalho.Segurando == false)
            {
                atalho.Recomecar();
            }
            if (modo != ModoFechado)
            {
                return;
            }
            Abrir(ModoFixo, false);
        }




        //Abrir
        //------------------------------------------------------------------

        private void Abrir(int modoInicial, bool paraTras, bool soAquecer = false)
        {
            try
            {
                PararLimpezaMemoria();
                aquecendo = soAquecer;
                escolhaFeita = false;
                tempoSemFoco = 0;
                janelaAnterior = soAquecer ? IntPtr.Zero : Win32.GetForegroundWindow();
                if (janelaAnterior == hwnd)
                {
                    janelaAnterior = IntPtr.Zero;
                }

                // 1) monitor onde esta o rato
                Win32.POINT p;
                Win32.GetCursorPos(out p);
                IntPtr mon = Win32.MonitorFromPoint(p, Win32.MONITOR_DEFAULTTONEAREST);
                Win32.MONITORINFO info = new Win32.MONITORINFO();
                info.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Win32.MONITORINFO));
                Win32.GetMonitorInfo(mon, ref info);
                monitor = info.rcMonitor;
                escala = Win32.EscalaDoMonitor(mon);

                // 2) foto do ecra numa thread a parte, enquanto o resto e preparado
                //    (a nossa janela esta escondida pelo DWM, por isso nao aparece na foto)
                Win32.RECT monitorFoto = monitor;
                double desfoque = Definicoes.Atual.Desfoque * escala;
                Task<CapturaEcra> tarefaFoto = Task.Run(() => CapturaEcra.Capturar(monitorFoto, desfoque));
                captura = null;

                // 3) por a janela por cima do monitor (ainda invisivel)
                if (soAquecer == false)
                {
                    Win32.MudarEstiloEx(hwnd, 0, Win32.WS_EX_TRANSPARENT);
                }
                PosicionarJanela();
                if (soAquecer == false && App.Barra != null)
                {
                    // a barra de tarefas nao aparece na foto do ecra: tem de ficar por cima do anel
                    App.Barra.SubirAoTopo();
                }
                double dpiWpf = VisualTreeHelper.GetDpi(this).DpiScaleX;
                if (dpiWpf > 0.1)
                {
                    escala = dpiWpf;
                }
                larguraDip = monitor.Largura / escala;
                alturaDip = monitor.Altura / escala;

                // 4) tamanho e posicao: sempre no centro do ecra
                double maximo = (Math.Min(larguraDip, alturaDip) / 2 - 70) / 200.0;
                s = Math.Max(0.45, Math.Min(Definicoes.Atual.Tamanho, maximo));
                centro = new Point(larguraDip / 2, alturaDip / 2);
                rato = new Point((p.X - monitor.Left) / escala, (p.Y - monitor.Top) / escala);
                ratoInicial = rato;
                ratoUltimoFrame = rato;
                ratoAtivo = false;
                ratoEmPausa = false;
                ultimoSobRato = null;
                pendenteRato = null;

                // 5) janelas abertas e construir tudo.
                //    Icones que ainda nao estao guardados nao fazem esperar: chegam daqui a pouco.
                grupos = ListaJanelas.ObterGrupos();
                foreach (GrupoApp g in grupos)
                {
                    g.Icone = Icones.JaCarregado(g);
                }
                CacheMiniaturas.Limpar();
                ConstruirTudo();

                // 6) escolha inicial: a app anterior (como o Alt + Tab)
                aFechar = false;
                tempoAberto = 0;
                alvoAtual = null;
                int inicial = IndiceInicial(paraTras);
                if (inicial >= 0)
                {
                    anel.Selecionar(inicial, true);
                    MudarAlvo(anel.Itens[inicial]);
                }

                // 7) a foto do ecra (normalmente ja esta pronta)
                captura = tarefaFoto.Result;
                imagemFundo.Source = captura.Nitida;
                foreach (PainelVidro pv in paineis)
                {
                    pv.DefinirFundo(captura.Nitida, captura.Desfocada, larguraDip, alturaDip);
                }

                // 8) animacao de entrada
                anel.Entrada.Saltar(0.93);
                anel.Entrada.Alvo = 1;
                anel.Opacidade.Saltar(0);
                anel.Opacidade.Alvo = 1;
                escurecerMola.Saltar(0);
                escurecerMola.Alvo = Definicoes.Atual.EscurecerFundo;
                escurecer.Opacity = 0;

                modo = modoInicial;
                if (soAquecer == false)
                {
                    atalho.AnelAberto = true;
                    if (modoInicial == ModoFixo)
                    {
                        atalho.Segurando = false;
                    }
                }
                else if (Definicoes.Atual.MostrarPrevisoes == true && anel.ItemSelecionado != null)
                {
                    // aquecer tambem os cartoes das janelas
                    AbrirPrevisoes(anel.ItemSelecionado);
                }

                // 9) esperar que o WPF desenhe e so depois mostrar (sem piscar).
                //    Se o Alt for solto antes disso, troca de app sem o anel chegar a aparecer.
                visivel = false;
                framesAteMostrar = 2;
                ComecarDesenho();
                VigiarAbertura();

                CarregarIconesQueFaltam();
                if (soAquecer == false)
                {
                    IndiceApps.AtualizarSeAntigo();
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Abrir anel");
                Esconder(false);
            }
        }

        // Os icones que ainda nao estavam guardados: carregar noutra thread e por no anel quando chegarem
        private void CarregarIconesQueFaltam()
        {
            List<GrupoApp> faltam = new List<GrupoApp>();
            foreach (ItemAnel item in itensAnel)
            {
                GrupoApp g = item.Dados as GrupoApp;
                if (g != null && g.Icone == null)
                {
                    faltam.Add(g);
                }
            }
            foreach (GrupoApp g in gruposExtra)
            {
                if (g.Icone == null)
                {
                    faltam.Add(g);
                }
            }
            if (faltam.Count == 0)
            {
                return;
            }
            Icones.CarregarEmFundo(faltam, (g) =>
            {
                if (anel == null || (modo == ModoFechado && aquecendo == false))
                {
                    return;
                }
                for (int i = 0; i < anel.Itens.Count; i++)
                {
                    if (anel.Itens[i].Dados == g)
                    {
                        anel.Itens[i].Icone = g.Icone;
                        anel.TrocarIcone(i, g.Icone);
                    }
                }
            });
        }

        // true se a janela que se ve no centro do ecra e de outro programa
        // (menus e dicas do proprio Aro nao contam)
        private bool EstaTapado()
        {
            Win32.POINT centroEcra;
            centroEcra.X = monitor.Left + monitor.Largura / 2;
            centroEcra.Y = monitor.Top + monitor.Altura / 2;
            IntPtr la = Win32.WindowFromPoint(centroEcra);
            if (la == IntPtr.Zero)
            {
                return false;
            }
            uint pid;
            Win32.GetWindowThreadProcessId(la, out pid);
            return pid != Util.IdProcesso;
        }

        // Se daqui a 1 segundo o anel ainda nao apareceu (o WPF nao desenhou, por exemplo
        // com o ecra desligado), desistir: nunca deixar o anel "aberto" escondido a gastar.
        private DispatcherTimer vigiaAbertura;
        private void VigiarAbertura()
        {
            if (vigiaAbertura == null)
            {
                vigiaAbertura = new DispatcherTimer(DispatcherPriority.Normal);
                vigiaAbertura.Interval = TimeSpan.FromSeconds(1);
                vigiaAbertura.Tick += (o, e) =>
                {
                    vigiaAbertura.Stop();
                    if (modo != ModoFechado && visivel == false)
                    {
                        if (aquecendo == false)
                        {
                            Registo.Escrever("Aviso: o anel nao chegou a aparecer; fechado");
                        }
                        Esconder(false);
                    }
                };
            }
            vigiaAbertura.Stop();
            vigiaAbertura.Start();
        }

        // Abre o anel invisivel uma vez, logo a seguir ao arranque: o Windows e o WPF
        // carregam tudo o que precisam (codigo, shader, letras) e o primeiro Alt + Q ja e rapido.
        public void Aquecer()
        {
            if (modo != ModoFechado)
            {
                return;
            }
            Abrir(ModoFixo, false, true);
        }

        private void TerminarAquecimento()
        {
            if (aquecendo == true)
            {
                Esconder(false);
            }
        }

        private void PosicionarJanela()
        {
            uint flags = Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW;
            Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, monitor.Left, monitor.Top, monitor.Largura, monitor.Altura, flags);
            // Se o monitor tem outra escala, o WPF muda o tamanho da janela ao mudar de monitor.
            // Por isso confirmamos e repetimos.
            Win32.RECT atual;
            Win32.GetWindowRect(hwnd, out atual);
            if (atual.Left != monitor.Left || atual.Top != monitor.Top || atual.Largura != monitor.Largura || atual.Altura != monitor.Altura)
            {
                Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, monitor.Left, monitor.Top, monitor.Largura, monitor.Altura, flags);
            }
        }

        // Limpa o Canvas e cria tudo de novo (assim muda logo se o tema ou o tamanho mudarem)
        private void ConstruirTudo()
        {
            LimparTudo();

            ConstruirItensAnel();
            anel = new AnelVisual();
            anel.Construir(itensAnel, centro, s);
            raiz.Children.Add(anel);
            paineis.Add(anel.Vidro);

            camadaBarra = new Canvas();
            raiz.Children.Add(camadaBarra);
            camadaPrevisoes = new Canvas();
            raiz.Children.Add(camadaPrevisoes);

            ConstruirBarra();
            if (itensAnel.Count == 0)
            {
                anel.DefinirSubtitulo("Não há janelas abertas");
            }

            if (captura != null)
            {
                foreach (PainelVidro pv in paineis)
                {
                    pv.DefinirFundo(captura.Nitida, captura.Desfocada, larguraDip, alturaDip);
                }
            }
        }

        private void LimparTudo()
        {
            FecharPrevisoes();
            FecharLinha();
            FecharMenu();
            FecharPesquisaUi();
            FecharContaGotasUi();
            FecharAvisoUi();
            foreach (PainelVidro pv in paineis)
            {
                pv.LimparFundo();
            }
            paineis.Clear();
            raiz.Children.Clear();
            anel = null;
            botoesBarra.Clear();
            barra = null;
        }

        // Regista um painel de vidro novo (para receber a foto do ecra e ser alinhado a cada frame)
        private PainelVidro NovoPainel(double raioCantos)
        {
            PainelVidro pv = new PainelVidro();
            pv.Forma = PainelVidro.FormaRetangulo;
            pv.RaioCantos = raioCantos;
            pv.LarguraCurva = 20 * s;
            paineis.Add(pv);
            if (captura != null)
            {
                pv.DefinirFundo(captura.Nitida, captura.Desfocada, larguraDip, alturaDip);
            }
            return pv;
        }

        private void RemoverPainel(PainelVidro pv)
        {
            paineis.Remove(pv);
            pv.LimparFundo();
        }




        //Fechar
        //------------------------------------------------------------------

        // animar = encolher e desaparecer; restaurar = devolver o foco a janela que estava antes
        public void Fechar(bool animar, bool restaurar)
        {
            if (modo == ModoFechado)
            {
                return;
            }
            if (animar == true && Definicoes.Atual.Animacoes == true && visivel == true)
            {
                aFechar = true;
                restaurarAoFechar = restaurar;
                atalho.Segurando = false;
                FecharPrevisoes();
                FecharLinha();
                FecharMenu();
                if (anel != null)
                {
                    anel.Entrada.Alvo = 0.9;
                    anel.Opacidade.Alvo = 0;
                }
                entradaBarra.Alvo = 0;
                escurecerMola.Alvo = 0;
                entradaPesquisa.Alvo = 0;
                entradaAviso.Alvo = 0;
                return;
            }
            Esconder(restaurar);
        }

        // Fecha ja (sem animacao)
        private void Esconder(bool restaurar)
        {
            if (aEsconder == true)
            {
                return;
            }
            aEsconder = true;
            bool eraAquecimento = aquecendo;
            bool estavaAberto = modo != ModoFechado && eraAquecimento == false;
            aquecendo = false;
            modo = ModoFechado;
            if (eraAquecimento == false)
            {
                // (no aquecimento o atalho nao foi tocado: pode estar a ser usado agora mesmo)
                atalho.Segurando = false;
                atalho.AnelAberto = false;
            }
            aFechar = false;
            visivel = false;

            try
            {
                LimparTudo();
                this.Cursor = null;

                Win32.EsconderComDwm(hwnd, true);
                Win32.MudarEstiloEx(hwnd, Win32.WS_EX_TRANSPARENT, 0);

                if (restaurar == true && estavaAberto == true && janelaAnterior != IntPtr.Zero && Win32.IsWindow(janelaAnterior))
                {
                    Acoes.Ativar(janelaAnterior);
                }

                Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, -32000, -32000, 1, 1, Win32.SWP_NOACTIVATE);
                imagemFundo.Source = null;
                captura = null;
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Esconder anel");
            }
            PararDesenho();
            aEsconder = false;
            AgendarLimpezaMemoria();
        }

        // A foto do ecra e as pecas do anel ocupam memoria. Pouco depois de fechar,
        // pede-se ao .NET para a devolver (2 s) e, se o anel continuar fechado,
        // tira-se da RAM tudo o que nao esta a ser usado (30 s).
        private void AgendarLimpezaMemoria()
        {
            if (limparMemoria == null)
            {
                limparMemoria = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
                limparMemoria.Interval = TimeSpan.FromSeconds(2);
                limparMemoria.Tick += (o, e) =>
                {
                    limparMemoria.Stop();
                    if (modo == ModoFechado)
                    {
                        App.LimparMemoria();
                    }
                };
            }
            limparMemoria.Stop();
            limparMemoria.Start();
            App.AgendarDevolverMemoria();
        }

        private void PararLimpezaMemoria()
        {
            if (limparMemoria != null)
            {
                limparMemoria.Stop();
            }
        }

        // Traz uma janela para a frente e fecha o anel
        private void FecharEAtivar(IntPtr janela)
        {
            Acoes.Ativar(janela);
            Esconder(false);
        }

        // Faz uma acao (abrir app...) enquanto ainda somos a janela da frente, e depois fecha
        private void FazerEFechar(Action acao)
        {
            try
            {
                acao();
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "FazerEFechar");
            }
            Esconder(false);
        }

        // Fecha, devolve o foco a janela de antes e so depois faz a acao
        // (para atalhos como Win + V ou Win + . que funcionam na janela que tem o foco).
        // Espera que as teclas estejam soltas (com o Alt ainda seguro, Win + . virava Win + Alt + .)
        // e que a nossa janela ja nao tenha o foco.
        private void FecharEDepois(Action acao, int esperaMs)
        {
            IntPtr alvo = JanelaParaDevolverFoco();
            Esconder(false);
            if (alvo != IntPtr.Zero)
            {
                Acoes.Ativar(alvo);
            }
            DateTime inicio = DateTime.Now;
            int vezesPronto = 0;
            DispatcherTimer t = new DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(25);
            t.Tick += (o, e) =>
            {
                double passou = (DateTime.Now - inicio).TotalMilliseconds;
                bool pronto = Win32.AlgumaModificadoraEmBaixo() == false && Win32.GetForegroundWindow() != hwnd;
                vezesPronto = pronto ? vezesPronto + 1 : 0;
                if ((passou >= esperaMs && vezesPronto >= 2) || passou > 2500)
                {
                    t.Stop();
                    try
                    {
                        if (alvo != IntPtr.Zero && Win32.IsWindow(alvo) == true && Win32.GetForegroundWindow() != alvo)
                        {
                            Acoes.Ativar(alvo);
                        }
                        acao();
                    }
                    catch (Exception ex)
                    {
                        Registo.Erro(ex, "FecharEDepois");
                    }
                }
            };
            t.Start();
        }

        // A janela que deve receber o foco quando o anel fecha para usar uma ferramenta:
        // a de antes, se for uma app; senao a ultima app usada (ex.: abriste o anel pela bandeja)
        private IntPtr JanelaParaDevolverFoco()
        {
            if (janelaAnterior != IntPtr.Zero && ListaJanelas.EhJanelaDeApp(Win32.GetAncestor(janelaAnterior, Win32.GA_ROOTOWNER)) == true)
            {
                return janelaAnterior;
            }
            IntPtr ultima = CacheMiniaturas.UltimaJanelaApp;
            if (ultima != IntPtr.Zero && Win32.IsWindow(ultima) == true)
            {
                return ultima;
            }
            return janelaAnterior;
        }

        private void AoPerderFoco(object sender, EventArgs e)
        {
            // clicaram noutro monitor, notificacao... fechar
            if (modo != ModoFechado && visivel == true && aEsconder == false)
            {
                Esconder(false);
            }
        }




        //Ciclo de desenho (um passo por frame)
        //------------------------------------------------------------------

        // O Windows so deixa um programa vir para a frente em certos casos.
        // Carregar no Alt "desbloqueia" isso (com Alt + Q o utilizador ja carregou no Alt).
        private void GanharFoco()
        {
            if (Acoes.ForcarFrente(hwnd) == false)
            {
                Registo.Escrever("Aviso: o anel nao conseguiu ficar com o foco");
            }
            this.Activate();
            this.Focus();
        }

        private void ComecarDesenho()
        {
            if (aDesenhar == false)
            {
                aDesenhar = true;
                ultimoTempo = TimeSpan.Zero;
                CompositionTarget.Rendering += AoDesenhar;
            }
        }

        private void PararDesenho()
        {
            if (aDesenhar == true)
            {
                aDesenhar = false;
                CompositionTarget.Rendering -= AoDesenhar;
            }
        }

        private void AoDesenhar(object sender, EventArgs e)
        {
            RenderingEventArgs re = e as RenderingEventArgs;
            TimeSpan agora = re != null ? re.RenderingTime : TimeSpan.FromTicks(DateTime.Now.Ticks);
            // o WPF as vezes chama duas vezes no mesmo frame
            if (agora == ultimoTempo)
            {
                return;
            }
            double dt = ultimoTempo == TimeSpan.Zero ? 1.0 / 60 : (agora - ultimoTempo).TotalSeconds;
            ultimoTempo = agora;
            dt = Util.Limitar(dt, 0, 0.05);

            try
            {
                if (visivel == false)
                {
                    // Alt solto antes de o anel aparecer (toque rapido): trocar de app
                    // sem o mostrar (como o Alt + Tab)
                    if (modo == ModoSegurar && aquecendo == false && atalho.TeclasSeguras() == false)
                    {
                        atalho.Segurando = false;
                        AoSoltarAtalho();
                        if (modo == ModoFechado)
                        {
                            return;
                        }
                    }

                    // ainda escondida: esperar que os frames fiquem prontos
                    framesAteMostrar--;
                    AlinharPaineis();
                    if (framesAteMostrar <= 0 && aquecendo == true)
                    {
                        // aquecimento feito: fechar sem nunca ter aparecido
                        Esconder(false);
                        return;
                    }
                    if (framesAteMostrar <= 0 && modo != ModoFechado)
                    {
                        Win32.DwmFlush();
                        Win32.EsconderComDwm(hwnd, false);
                        visivel = true;
                        GanharFoco();
                    }
                    return;
                }

                tempoAberto += dt;
                AtualizarRato();
                Passo(dt);
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "AoDesenhar");
                Esconder(false);
            }
        }

        private void Passo(double dt)
        {
            // seguranca: se o Windows nao nos avisou que as teclas foram soltas, ver o estado real
            if (modo == ModoSegurar && atalho.TeclasSeguras() == false)
            {
                atalho.Segurando = false;
                AoSoltarAtalho();
                if (modo == ModoFechado)
                {
                    return;
                }
            }

            // O anel aberto mas sem o foco, ou tapado por outra janela (ex.: o Gestor de Tarefas
            // com "sempre por cima" fica numa camada acima de todos os programas normais):
            // fechar, para nunca ficar aberto escondido a gastar.
            // (Com o Alt seguro nao: ai fecha sozinho quando o Alt e solto.)
            if (modo != ModoSegurar && aFechar == false && (Win32.GetForegroundWindow() != hwnd || EstaTapado() == true))
            {
                tempoSemFoco += dt;
                if (tempoSemFoco > 1.5)
                {
                    Registo.Escrever("Aviso: o anel ficou sem o foco ou tapado por outra janela; fechado");
                    Esconder(false);
                    return;
                }
            }
            else
            {
                tempoSemFoco = 0;
            }

            if ((modo == ModoSegurar || modo == ModoFixo) && aFechar == false && menuAberto == false)
            {
                AtualizarAlvoPeloRato(dt);
                VerificarPrevisoes();
            }

            double dtAnim = dt * Definicoes.Atual.VelocidadeAnimacao;
            AvancarMola(escurecerMola, dtAnim);
            escurecer.Opacity = Util.Limitar(escurecerMola.Valor, 0, 1);

            if (anel != null)
            {
                anel.Passo(dt);
            }
            PassoBarra(dtAnim);
            PassoPrevisoes(dtAnim);
            PassoPesquisa(dtAnim);
            PassoExtras(dtAnim);

            AlinharPaineis();
            AtualizarMiniaturas();

            bool pesquisaFechada = painelPesquisa == null || entradaPesquisa.Valor < 0.05;
            if (aFechar == true && (anel == null || anel.Opacidade.Valor < 0.03) && pesquisaFechada == true)
            {
                Esconder(restaurarAoFechar);
            }
        }

        // Avanca uma mola (ou salta logo para o fim, se as animacoes estiverem desligadas)
        private void AvancarMola(Mola m, double dt)
        {
            if (Definicoes.Atual.Animacoes == false)
            {
                m.Saltar(m.Alvo);
                return;
            }
            m.Passo(dt);
        }

        private void AlinharPaineis()
        {
            foreach (PainelVidro pv in paineis)
            {
                pv.AlinharFundo(raiz);
            }
        }

        private void AtualizarRato()
        {
            Win32.POINT p;
            Win32.GetCursorPos(out p);
            rato = new Point((p.X - monitor.Left) / escala, (p.Y - monitor.Top) / escala);
            // o rato so passa a escolher coisas depois de se mexer
            // (senao, ao abrir, escolhia logo o que estivesse por baixo dele)
            if (ratoAtivo == false && (rato - ratoInicial).Length > 4)
            {
                ratoAtivo = true;
            }
        }




        //Teclado
        //------------------------------------------------------------------

        private void AoCarregarTecla(object sender, KeyEventArgs e)
        {
            if (modo == ModoFechado)
            {
                return;
            }
            Key tecla = e.Key == Key.System ? e.SystemKey : e.Key;

            if (modo == ModoPesquisa)
            {
                TeclaNaPesquisa(tecla, e);
                return;
            }
            if (modo == ModoContaGotas || modo == ModoAviso)
            {
                if (tecla == Key.Escape)
                {
                    Fechar(false, true);
                    e.Handled = true;
                }
                return;
            }

            if (tecla == Key.Escape)
            {
                if (menuAberto == true)
                {
                    FecharMenu();
                }
                else
                {
                    Fechar(true, true);
                }
                e.Handled = true;
            }
            else if (tecla == Key.Enter || tecla == Key.Space)
            {
                Executar(alvoAtual, false);
                e.Handled = true;
            }
            else if (tecla == Key.Right || tecla == Key.Tab)
            {
                MoverSelecao(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
                e.Handled = true;
            }
            else if (tecla == Key.Left)
            {
                MoverSelecao(-1);
                e.Handled = true;
            }
            else if (tecla == Key.Down)
            {
                MoverJanela(1);
                e.Handled = true;
            }
            else if (tecla == Key.Up)
            {
                MoverJanela(-1);
                e.Handled = true;
            }
        }

        // Escrever uma letra com o anel aberto (modo fixo) comeca logo a pesquisa
        private void AoEscreverTexto(object sender, TextCompositionEventArgs e)
        {
            if (modo != ModoFixo || string.IsNullOrEmpty(e.Text))
            {
                return;
            }
            char c = e.Text[0];
            if (char.IsLetterOrDigit(c) == true)
            {
                AbrirPesquisa(e.Text);
                e.Handled = true;
            }
        }




        //Rato (cliques e roda)
        //------------------------------------------------------------------

        private void AoClicar(object sender, MouseButtonEventArgs e)
        {
            if (modo == ModoFechado || modo == ModoAviso || visivel == false || aFechar == true)
            {
                return;
            }
            if (modo == ModoContaGotas)
            {
                EscolherCor();
                e.Handled = true;
                return;
            }
            if (menuAberto == true)
            {
                // clique fora do menu fecha o menu
                FecharMenu();
                e.Handled = true;
                return;
            }
            if (modo == ModoPesquisa)
            {
                // clique fora da caixa de pesquisa fecha tudo
                if (painelPesquisa != null && painelPesquisa.IsMouseOver == false)
                {
                    Fechar(true, true);
                }
                return;
            }

            AtualizarRato();
            object sob = AlvoSobRato(rato);
            if (sob != null)
            {
                MudarAlvo(sob);
                Executar(sob, false);
            }
            else if (anel != null && anel.NoBuraco(rato) == true)
            {
                // clique no meio do anel: abre o que esta escolhido
                Executar(alvoAtual, false);
            }
            else
            {
                // clique fora: fechar sem escolher nada
                Fechar(true, true);
            }
            e.Handled = true;
        }

        private void AoClicarDireito(object sender, MouseButtonEventArgs e)
        {
            if (modo != ModoSegurar && modo != ModoFixo)
            {
                return;
            }
            AtualizarRato();
            object sob = AlvoSobRato(rato);
            if (sob == null)
            {
                Fechar(true, true);
                e.Handled = true;
                return;
            }
            MudarParaFixo();
            MudarAlvo(sob);
            AbrirMenu(sob);
            e.Handled = true;
        }

        // Botao do meio num cartao = fechar essa janela
        private void AoClicarMeio(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle)
            {
                return;
            }
            AtualizarRato();
            CartaoPrevisao c = AlvoSobRato(rato) as CartaoPrevisao;
            if (c != null && c.NovaJanela == false)
            {
                FecharJanelaDoCartao(c);
                e.Handled = true;
            }
        }

        private void AoRodar(object sender, MouseWheelEventArgs e)
        {
            if (modo != ModoSegurar && modo != ModoFixo)
            {
                return;
            }
            AtualizarRato();
            if (anel != null && anel.NoBuraco(rato) == true && Definicoes.Atual.MostrarMedia == true && ControloMedia.TemMedia == true)
            {
                // roda no meio do anel com musica a tocar = volume
                int vezes = Math.Max(1, Math.Abs(e.Delta) / 120);
                for (int i = 0; i < vezes; i++)
                {
                    Win32.PremirTecla(e.Delta > 0 ? Win32.VK_VOLUME_UP : Win32.VK_VOLUME_DOWN);
                }
            }
            else
            {
                MoverSelecao(e.Delta > 0 ? -1 : 1);
            }
            e.Handled = true;
        }




        //Utilidades de desenho
        //------------------------------------------------------------------

        private TextBlock Texto(string t, double tamanho, bool suave = false, bool negrito = false)
        {
            TextBlock tb = new TextBlock();
            tb.Text = t;
            tb.FontFamily = Tema.FonteTexto;
            tb.FontSize = tamanho;
            tb.Foreground = suave ? Tema.PincelTextoSuave : Tema.PincelTexto;
            tb.FontWeight = negrito ? FontWeights.SemiBold : FontWeights.Normal;
            tb.TextTrimming = TextTrimming.CharacterEllipsis;
            tb.IsHitTestVisible = false;
            TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Ideal);
            return tb;
        }

        private TextBlock Glifo(string g, double tamanho)
        {
            TextBlock tb = new TextBlock();
            tb.Text = g;
            tb.FontFamily = Tema.FonteIcones;
            tb.FontSize = tamanho;
            tb.Foreground = Tema.PincelTexto;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.VerticalAlignment = VerticalAlignment.Center;
            tb.IsHitTestVisible = false;
            return tb;
        }

        private static void Colocar(UIElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
        }

        // Retangulo de um elemento no Canvas raiz (DIP)
        private Rect RetanguloDe(FrameworkElement e)
        {
            try
            {
                if (e == null || e.ActualWidth <= 0)
                {
                    return Rect.Empty;
                }
                return e.TransformToAncestor(raiz).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
            }
            catch (InvalidOperationException)
            {
                return Rect.Empty;
            }
        }
    }
}
