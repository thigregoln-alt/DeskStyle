using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Aro.Animacao;
using Aro.Interface;
using Aro.Nativo;
using Aro.Vidro;

namespace Aro.Barra
{
    // A barra de tarefas do Aro: curta, centrada e colada ao fundo do ecra, com o vidro do anel.
    // Este ficheiro tem o "nucleo": a janela, aparecer / desaparecer e o desenho por frame.
    //
    // Os outros pedacos:
    //   JanelaBarra.Itens.cs   -> o que esta na barra (Iniciar, apps, musica, rede, relogio...)
    //   JanelaBarra.Rato.cs    -> o que acontece ao passar o rato e ao clicar
    //   JanelaBarra.Janelas.cs -> avisos do Windows: janelas novas, maximizadas, ecra inteiro
    //   BarraWindows.cs        -> esconder a barra do Windows (e repo-la sempre)
    //
    // A janela ocupa toda a largura do ecra, mas so existe (SetWindowRgn) no sitio da barra: os lados
    // deixam passar os cliques, e a barra pode crescer sem a janela mudar de tamanho (nao pisca).
    // Tal como no anel, por tras do vidro esta uma imagem do ecra, so que aqui e ao vivo (FundoVivo).
    public partial class JanelaBarra : Window
    {
        private const double Altura = 48;       // a mesma da barra do Windows 11
        private const double Ponta = 9;         // pontas de baixo, que abrem para os lados
        private const double RaioCantos = 15;
        private const double Folga = 7;         // espaco antes do primeiro e depois do ultimo item

        private IntPtr hwnd;
        private Win32.RECT monitor;
        private IntPtr hMonitor;
        private Win32.RECT faixa;               // sitio da janela no ecra (pixeis)
        private double escala = 1;
        private double larguraDip = 1;

        private Canvas raiz;
        private Image fundoNitido;
        private Canvas conteudo;                // tudo o que sobe e desce com a barra
        private TranslateTransform deslizar = new TranslateTransform();
        private PainelVidro vidro;
        private Canvas camadaItens;

        private FundoVivo fundo;
        private bool aoVivo = false;            // o Windows deixa ver o que esta por tras da barra
        private EstadoSistema estado;
        private EtiquetaBarra etiqueta;
        private Window tiraFundo;               // 1 pixel no fundo do ecra, para a barra voltar

        // animacao
        private Mola posicao = new Mola(0, 380, 36);    // 0 = fora do ecra, 1 = no sitio
        private Mola bolhaX = new Mola(0, 620, 42);
        private Mola bolhaLargura = new Mola(20, 620, 42);
        private Mola bolhaForca = new Mola(0, 520, 44);
        private Mola luzForca = new Mola(0, 300, 34);
        private bool aDesenhar = false;
        private TimeSpan ultimoTempo = TimeSpan.Zero;
        private bool noEcra = false;
        private int regiao0 = -1;
        private int regiao1 = -1;
        private double barraX0 = 0;             // limites da barra (DIP), sem as pontas
        private double barraX1 = 0;

        private DispatcherTimer reposicionar;
        private uint mensagemShell;
        private uint mensagemBarraCriada;
        private bool podeFechar = false;




        //Constructor
        //------------------------------------------------------------------

        public JanelaBarra()
        {
            this.Title = "Aro";
            this.WindowStyle = WindowStyle.None;
            this.ResizeMode = ResizeMode.NoResize;
            this.ShowInTaskbar = false;
            this.ShowActivated = false;
            this.Topmost = true;
            this.Focusable = false;
            this.Background = Brushes.Black;
            this.Left = -32000;
            this.Top = -32000;
            this.Width = 1;
            this.Height = 1;

            fundoNitido = new Image();
            fundoNitido.Stretch = Stretch.Fill;
            RenderOptions.SetBitmapScalingMode(fundoNitido, BitmapScalingMode.NearestNeighbor);

            vidro = new PainelVidro(true);
            vidro.RaioCantos = RaioCantos;
            vidro.Margem = Ponta;
            vidro.LarguraCurva = 15;
            vidro.FatorRefracao = 0.75;
            vidro.FatorTinta = 1.2;
            vidro.Height = Altura;
            vidro.IsHitTestVisible = false;

            camadaItens = new Canvas();
            camadaItens.IsHitTestVisible = false;
            conteudo = new Canvas();
            conteudo.RenderTransform = deslizar;
            conteudo.Children.Add(vidro);
            conteudo.Children.Add(camadaItens);

            raiz = new Canvas();
            raiz.Background = Brushes.Transparent;
            raiz.Children.Add(fundoNitido);
            raiz.Children.Add(conteudo);
            this.Content = raiz;

            reposicionar = new DispatcherTimer();
            reposicionar.Interval = TimeSpan.FromMilliseconds(400);
            reposicionar.Tick += (o, e) =>
            {
                reposicionar.Stop();
                Posicionar();
            };
        }




        //Ligar / desligar
        //------------------------------------------------------------------

        public void Ligar()
        {
            hwnd = new WindowInteropHelper(this).EnsureHandle();
            Win32.MudarEstiloEx(hwnd, Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE, Win32.WS_EX_APPWINDOW);
            Win32.MudarAtributoDwm(hwnd, Win32.DWMWA_TRANSITIONS_FORCEDISABLED, 1);
            Win32.MudarAtributoDwm(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, 1);
            Win32.MudarAtributoDwm(hwnd, Win32.DWMWA_BORDER_COLOR, unchecked((int)0xFFFFFFFE));

            // sem isto a barra ver-se-ia a si propria no vidro
            aoVivo = Environment.OSVersion.Version.Build >= 19041 && Win32.SetWindowDisplayAffinity(hwnd, Win32.WDA_EXCLUDEFROMCAPTURE);
            if (aoVivo == false)
            {
                Registo.Escrever("O Windows nao deixa ver por tras da barra (erro " + Marshal.GetLastWin32Error() + "): o vidro usa o papel de parede");
            }

            fundo = new FundoVivo();
            estado = new EstadoSistema();
            estado.Mudou += AoMudarEstado;
            etiqueta = new EtiquetaBarra();
            etiqueta.Preparar();
            CriarTiraFundo();

            HwndSource.FromHwnd(hwnd).AddHook(AoReceberMensagem);
            mensagemShell = Win32.RegisterWindowMessage("SHELLHOOK");
            mensagemBarraCriada = Win32.RegisterWindowMessage("TaskbarCreated");

            this.Show();
            Posicionar();
            LigarRato();
            CriarItens();
            LigarAvisos();
            App.EcraAtivoMudou += AoMudarEcra;
            BarraWindows.Esconder(Definicoes.Atual.BarraEsconder);
            AtualizarVisibilidade();
            Registo.Escrever("Barra de tarefas ligada" + (aoVivo ? " (vidro ao vivo)" : "") + (vidro.TemEfeito ? "" : " (vidro simples)"));
        }

        public void Desligar()
        {
            App.EcraAtivoMudou -= AoMudarEcra;
            DesligarAvisos();
            DesligarItens();
            PararDesenho();
            reposicionar.Stop();
            if (fundo != null)
            {
                fundo.Dispose();
            }
            if (estado != null)
            {
                estado.Dispose();
            }
            if (etiqueta != null)
            {
                etiqueta.Close();
            }
            if (tiraFundo != null)
            {
                tiraFundo.Close();
            }
            podeFechar = true;
            this.Close();
            BarraWindows.Mostrar();
            Registo.Escrever("Barra de tarefas desligada");
        }

        // Alt + F4 nao fecha a barra
        protected override void OnClosing(CancelEventArgs e)
        {
            if (podeFechar == false)
            {
                e.Cancel = true;
            }
            base.OnClosing(e);
        }

        // Mudaram as definicoes (tema, desfoque, musica na barra...)
        public void AplicarDefinicoes()
        {
            BarraWindows.Esconder(Definicoes.Atual.BarraEsconder);
            Posicionar();
            AtualizarMedia();
            AtualizarCobertura();
        }

        private void AoMudarEcra()
        {
            if (App.EcraAtivo == true)
            {
                AtualizarRelogio();
                estado.Atualizar();
                reposicionar.Stop();
                reposicionar.Start();
                if (noEcra == true && aoVivo == true)
                {
                    fundo.Ligar();
                }
            }
            else
            {
                fundo.Parar();
            }
        }




        //Sitio no ecra
        //------------------------------------------------------------------

        private void Posicionar()
        {
            Win32.POINT origem = new Win32.POINT();     // (0, 0) esta sempre no monitor principal
            hMonitor = Win32.MonitorFromPoint(origem, Win32.MONITOR_DEFAULTTONEAREST);
            Win32.MONITORINFO info = new Win32.MONITORINFO();
            info.cbSize = Marshal.SizeOf(typeof(Win32.MONITORINFO));
            Win32.GetMonitorInfo(hMonitor, ref info);
            monitor = info.rcMonitor;
            escala = Win32.EscalaDoMonitor(hMonitor);

            faixa = monitor;
            faixa.Top = monitor.Bottom - (int)Math.Round(Altura * escala);
            larguraDip = faixa.Largura / escala;

            fundo.Configurar(faixa, Definicoes.Atual.Desfoque * 1.5 * escala);
            if (aoVivo == false)
            {
                BitmapSource papel = JanelaDefinicoes.CortarParaCaber(JanelaDefinicoes.CarregarPapelDeParede(), monitor.Largura, monitor.Altura);
                int linhas = Math.Max(1, (int)(papel.PixelHeight * (faixa.Altura / (double)monitor.Altura)));
                fundo.UsarImagem(new CroppedBitmap(papel, new Int32Rect(0, papel.PixelHeight - linhas, papel.PixelWidth, linhas)));
            }

            fundoNitido.Source = fundo.Nitida;
            fundoNitido.Width = larguraDip;
            fundoNitido.Height = faixa.Altura / escala;
            vidro.DefinirFundo(fundo.Nitida, fundo.Desfocada, larguraDip, faixa.Altura / escala);
            vidro.AplicarAparencia();
            Canvas.SetTop(vidro, faixa.Altura / escala - Altura);
            Canvas.SetTop(camadaItens, faixa.Altura / escala - Altura);

            regiao0 = -1;
            regiao1 = -1;
            if (noEcra == true)
            {
                PorNoEcra();
            }
            PosicionarTiraFundo();
            ComecarDesenho();
        }

        private void PorNoEcra()
        {
            uint flags = Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW;
            Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, faixa.Left, faixa.Top, faixa.Largura, faixa.Altura, flags);
            // se o monitor tem outra escala, o WPF muda o tamanho ao mudar de monitor: confirmar
            Win32.RECT r;
            Win32.GetWindowRect(hwnd, out r);
            if (r.Left != faixa.Left || r.Top != faixa.Top || r.Largura != faixa.Largura || r.Altura != faixa.Altura)
            {
                Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, faixa.Left, faixa.Top, faixa.Largura, faixa.Altura, flags);
            }
        }

        // Volta a por a barra por cima das outras janelas "sempre por cima" (o anel usa isto ao abrir)
        public void SubirAoTopo()
        {
            if (noEcra == true)
            {
                Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
            }
        }

        // Mostra a barra ou manda-a para fora do ecra, conforme o que esta a frente
        private void AtualizarVisibilidade()
        {
            bool mostrar = ecraInteiro == false && aEspreitar == false && (coberta == false || revelada == true || menu != null);
            // primeiro o alvo: mexer na janela pode desenhar um frame a meio, e ele nao pode julgar que e para sair
            posicao.Alvo = mostrar ? 1 : 0;
            if (mostrar == true && noEcra == false)
            {
                noEcra = true;
                AtualizarZona(true);
                if (aoVivo == true)
                {
                    // fotografar antes de aparecer: assim a barra ja sobe com o fundo certo
                    fundo.CapturarJa();
                    if (App.EcraAtivo == true)
                    {
                        fundo.Ligar();
                    }
                }
                PorNoEcra();
            }
            if (mostrar == false)
            {
                LargarRato();
            }
            ComecarDesenho();
            AtualizarTiraFundo();
        }

        private void SairDoEcra()
        {
            noEcra = false;
            fundo.Parar();
            Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, -32000, -32000, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
            AtualizarTiraFundo();
        }




        //Desenho (um passo por frame, so enquanto alguma coisa se mexe)
        //------------------------------------------------------------------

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
            TimeSpan agora = ((RenderingEventArgs)e).RenderingTime;
            if (agora == ultimoTempo)
            {
                return;
            }
            double dt = ultimoTempo == TimeSpan.Zero ? 1.0 / 60 : (agora - ultimoTempo).TotalSeconds;
            ultimoTempo = agora;
            dt = Util.Limitar(dt, 0, 0.05) * Definicoes.Atual.VelocidadeAnimacao;

            bool mexe = Avancar(posicao, dt);
            mexe |= Avancar(bolhaX, dt);
            mexe |= Avancar(bolhaLargura, dt);
            mexe |= Avancar(bolhaForca, dt);
            mexe |= Avancar(luzForca, dt);
            for (int i = itens.Count - 1; i >= 0; i--)
            {
                ItemBarra it = itens[i];
                mexe |= Avancar(it.Entrada, dt);
                mexe |= Avancar(it.Escala, dt);
                mexe |= Avancar(it.LarguraTraco, dt);
                mexe |= Avancar(it.Luz, dt);
                if (it.ASair == true && it.Entrada.Valor < 0.01)
                {
                    camadaItens.Children.Remove(it.Visual);
                    itens.RemoveAt(i);
                }
            }

            Arrumar();
            deslizar.Y = (1 - posicao.Valor) * (Altura + 4);
            vidro.AlinharFundo(raiz);

            if (noEcra == true && posicao.Alvo == 0 && posicao.Valor < 0.01)
            {
                SairDoEcra();
            }
            if (mexe == false)
            {
                AtualizarZona(false);
                PararDesenho();
            }
        }

        // true = ainda se esta a mexer
        private static bool Avancar(Mola m, double dt)
        {
            if (Definicoes.Atual.Animacoes == false)
            {
                m.Saltar(m.Alvo);
                return false;
            }
            if (m.Parada == true)
            {
                m.Saltar(m.Alvo);
                return false;
            }
            m.Passo(dt);
            return true;
        }

        // Poe cada item no seu lugar, centra a barra e atualiza o vidro
        private void Arrumar()
        {
            double total = Folga * 2;
            foreach (ItemBarra it in itens)
            {
                total += it.Largura * Math.Max(0, it.Entrada.Valor);
            }
            barraX0 = (larguraDip - total) / 2;
            barraX1 = barraX0 + total;

            double x = barraX0 + Folga;
            foreach (ItemBarra it in itens)
            {
                double presenca = Util.Limitar(it.Entrada.Valor, 0, 1);
                double ocupa = it.Largura * Math.Max(0, it.Entrada.Valor);
                it.X = x;
                Canvas.SetLeft(it.Visual, x + (ocupa - it.Largura) / 2);
                it.Visual.Opacity = presenca;
                double k = (0.5 + 0.5 * presenca) * it.Escala.Valor;
                it.Escalar.ScaleX = k;
                it.Escalar.ScaleY = k;
                if (it.Traco != null)
                {
                    it.Traco.Width = Math.Max(0, it.LarguraTraco.Valor);
                }
                if (it.Realce != null)
                {
                    it.Realce.Opacity = Util.Limitar(it.Luz.Valor, 0, 1);
                }
                x += ocupa;
            }

            // a bolha vai atras do item com o rato, mesmo que ele se mexa
            if (sobRato != null)
            {
                bolhaX.Alvo = sobRato.X + sobRato.Largura / 2;
                bolhaLargura.Alvo = sobRato.Largura - 4;
            }
            Canvas.SetLeft(vidro, barraX0 - Ponta);
            vidro.Width = total + Ponta * 2;
            double meio = (barraX0 + barraX1) / 2;
            vidro.DefinirBarra(bolhaX.Valor - meio, 0, Math.Max(1, bolhaLargura.Valor / 2), Altura / 2 - 4,
                Util.Limitar(bolhaForca.Valor, 0, 1), Util.Limitar(luzForca.Valor, 0, 1), ratoX - meio);
            AtualizarZona(true);
        }

        // Parte da janela que existe (o resto deixa passar os cliques) e que se fotografa.
        // soCrescer = a meio de uma animacao so aumenta; no fim fica a medida.
        private void AtualizarZona(bool soCrescer)
        {
            int a = (int)Math.Floor((barraX0 - Ponta) * escala) - 1;
            int b = (int)Math.Ceiling((barraX1 + Ponta) * escala) + 1;
            if (soCrescer == true && regiao0 >= 0)
            {
                a = Math.Min(a, regiao0);
                b = Math.Max(b, regiao1);
            }
            a = Util.Limitar(a, 0, faixa.Largura);
            b = Util.Limitar(b, a, faixa.Largura);
            if (a == regiao0 && b == regiao1)
            {
                return;
            }
            regiao0 = a;
            regiao1 = b;
            // (o Windows fica dono da regiao: nao se apaga)
            Win32.SetWindowRgn(hwnd, Win32.CreateRectRgn(a, 0, b, faixa.Altura), true);
            fundo.DefinirZona(a, b);
        }
    }
}
