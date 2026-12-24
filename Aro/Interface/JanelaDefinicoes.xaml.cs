using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Aro.Fundo;
using Aro.Janelas;
using Aro.Nativo;
using Aro.Teclado;
using Aro.Vidro;

namespace Aro.Interface
{
    // Janela de definicoes do Aro.
    // A esquerda escolhe-se a pagina (Aparencia, Atalho, Comportamento, Barra de tarefas, Fundo animado, Sobre).
    // Na pagina Aparencia ha um anel a funcionar a serio por cima do teu papel de parede,
    // que muda logo quando mexes nas opcoes. Cada mudanca aplica-se logo e fica guardada.
    public partial class JanelaDefinicoes : Window
    {
        private const string EnderecoGitHub = "https://github.com/thigregoln-alt/DeskStyle";

        private bool aCarregar = false;

        // pre-visualizacao
        private AnelVisual anelPrevia;
        private Image imagemPapel;
        private BitmapSource papelOriginal;
        private TimeSpan ultimoTempo = TimeSpan.Zero;
        private double tempo = 0;
        private double ultimaInteracao = -10;
        private double ultimaTrocaAuto = 0;
        private bool aDesenhar = false;
        private DispatcherTimer reconstruirDepois;




        //Constructor
        //------------------------------------------------------------------

        public JanelaDefinicoes()
        {
            InitializeComponent();
            try
            {
                BitmapImage logo = new BitmapImage(new Uri("pack://application:,,,/Recursos/aro.ico"));
                imagemLogo.Source = logo;
                imagemLogoGrande.Source = logo;
                this.Icon = logo;
            }
            catch
            {
            }
            textoVersao.Text = "Versão " + Atualizador.Nome(Atualizador.VersaoAtual);

            this.SourceInitialized += AoCriarJanela;
            this.Loaded += (o, e) =>
            {
                ReconstruirPrevia();
                AtualizarDesenho();
            };
            Action aoMudarEcra = () => AtualizarDesenho();
            App.EcraAtivoMudou += aoMudarEcra;
            this.Closed += (o, e) =>
            {
                App.EcraAtivoMudou -= aoMudarEcra;
                Atualizador.Mudou -= AtualizarVersao;
                FundoAnimado.Mudou -= AtualizarFundo;
                PararDesenho();
            };
            this.IsVisibleChanged += (o, e) => AtualizarDesenho();
            // so anima com a janela a frente: atras de outras janelas nao gasta nada
            this.Activated += (o, e) => AtualizarDesenho();
            this.Deactivated += (o, e) => AtualizarDesenho();
            // minimizada: parar a animacao da pre-visualizacao (nao se ve, nao gasta)
            this.StateChanged += (o, e) => AtualizarDesenho();
            telaPrevia.SizeChanged += (o, e) => PedirReconstrucao();
            telaPrevia.MouseMove += AoMexerNaPrevia;
            telaPrevia.MouseWheel += AoRodarNaPrevia;

            reconstruirDepois = new DispatcherTimer();
            reconstruirDepois.Interval = TimeSpan.FromMilliseconds(60);
            reconstruirDepois.Tick += (o, e) =>
            {
                reconstruirDepois.Stop();
                ReconstruirPrevia();
            };

            CriarListaDeTeclas();
            CarregarValores();
            LigarEventos();
            AtualizarVersao();
            Atualizador.Mudou += AtualizarVersao;
            AtualizarFundo();
            FundoAnimado.Mudou += AtualizarFundo;
        }

        // Barra de titulo escura e, no Windows 11, fundo "Mica"
        private void AoCriarJanela(object sender, EventArgs e)
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            Win32.MudarAtributoDwm(h, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, 1);
            if (Environment.OSVersion.Version.Build >= 22621)
            {
                HwndSource fonte = HwndSource.FromHwnd(h);
                if (fonte != null && fonte.CompositionTarget != null)
                {
                    fonte.CompositionTarget.BackgroundColor = Colors.Transparent;
                }
                Win32.MARGINS m = new Win32.MARGINS();
                m.Esquerda = -1;
                m.Direita = -1;
                m.Cima = -1;
                m.Baixo = -1;
                Win32.DwmExtendFrameIntoClientArea(h, ref m);
                Win32.MudarAtributoDwm(h, Win32.DWMWA_SYSTEMBACKDROP_TYPE, 2);
                this.Background = new SolidColorBrush(Color.FromArgb(0x88, 0x10, 0x12, 0x17));
            }
        }




        //Paginas
        //------------------------------------------------------------------

        private void MostrarPagina(ScrollViewer pagina)
        {
            ScrollViewer[] todas = { paginaAparencia, paginaAtalho, paginaComportamento, paginaBarra, paginaFundo, paginaSobre };
            foreach (ScrollViewer p in todas)
            {
                p.Visibility = p == pagina ? Visibility.Visible : Visibility.Collapsed;
            }
            AtualizarDesenho();
        }

        public void MostrarPaginaBarra()
        {
            navBarra.IsChecked = true;
        }

        // A pre-visualizacao so anima quando se ve e a janela esta a frente
        // (noutras paginas, atras de outras janelas ou com o ecra desligado nao gasta nada)
        private void AtualizarDesenho()
        {
            bool ver = this.IsVisible == true && this.IsActive == true && this.WindowState != WindowState.Minimized
                && paginaAparencia.Visibility == Visibility.Visible && App.EcraAtivo == true;
            if (ver == true && aDesenhar == false)
            {
                aDesenhar = true;
                ultimoTempo = TimeSpan.Zero;
                CompositionTarget.Rendering += AoDesenhar;
            }
            else if (ver == false)
            {
                PararDesenho();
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




        //Valores
        //------------------------------------------------------------------

        public void CarregarValores()
        {
            aCarregar = true;
            Definicoes d = Definicoes.Atual;

            sliderTamanho.Value = d.Tamanho;
            sliderFlex.Value = d.Flexibilidade;
            vidroClaro.IsChecked = "Escuro".Equals(d.Tema) == false;
            vidroEscuro.IsChecked = "Escuro".Equals(d.Tema);
            sliderBrilho.Value = d.Brilho;
            sliderDesfoque.Value = d.Desfoque;
            sliderRefracao.Value = d.Refracao;
            sliderEscurecer.Value = d.EscurecerFundo;
            checkAnimacoes.IsChecked = d.Animacoes;
            sliderVelocidade.Value = d.VelocidadeAnimacao;

            atalhoAltQ.IsChecked = "AltQ".Equals(d.Atalho);
            atalhoAltTab.IsChecked = "AltTab".Equals(d.Atalho);
            atalhoCtrlAlt.IsChecked = "CtrlAlt".Equals(d.Atalho);
            atalhoCtrlWin.IsChecked = "CtrlWin".Equals(d.Atalho);
            atalhoCtrlShift.IsChecked = "CtrlShift".Equals(d.Atalho);
            sliderAtraso.Value = d.AtrasoAbrir;

            checkPrevisoes.IsChecked = d.MostrarPrevisoes;
            checkMedia.IsChecked = d.MostrarMedia;
            checkIniciar.IsChecked = d.IniciarComWindows;
            checkAtualizar.IsChecked = d.AtualizarSozinho;

            checkBarra.IsChecked = d.BarraTarefas;
            checkBarraEsconder.IsChecked = d.BarraEsconder;
            checkBarraMedia.IsChecked = d.BarraMedia;

            checkFundo.IsChecked = d.FundoAnimado;
            fundoBuraco.IsChecked = string.IsNullOrEmpty(d.FundoVideo);
            fundoMeu.IsChecked = string.IsNullOrEmpty(d.FundoVideo) == false;

            if (EfeitoVidro.Disponivel == false)
            {
                textoEstadoVidro.Text = "A placa gráfica não suporta o efeito completo: está a ser usado um vidro simples. Vê o registo para saber porquê.";
                textoEstadoVidro.Visibility = Visibility.Visible;
            }
            else if (EfeitoVidro.Completo == false)
            {
                textoEstadoVidro.Text = "Efeito de vidro em modo simples (sem a fusão líquida da bolha).";
                textoEstadoVidro.Visibility = Visibility.Visible;
            }
            else
            {
                textoEstadoVidro.Text = "";
                textoEstadoVidro.Visibility = Visibility.Collapsed;
            }

            AtualizarTextos();
            aCarregar = false;
        }

        private void AtualizarTextos()
        {
            Definicoes d = Definicoes.Atual;
            textoAtalho.Text = AtalhoTeclado.NomeAtalho();
            valorTamanho.Text = Math.Round(sliderTamanho.Value * 100) + "%";
            valorFlex.Text = Math.Round(sliderFlex.Value * 100) + "%";
            valorBrilho.Text = Math.Round(sliderBrilho.Value * 100) + "%";
            valorDesfoque.Text = Math.Round(sliderDesfoque.Value).ToString();
            valorRefracao.Text = Math.Round(sliderRefracao.Value).ToString();
            valorEscurecer.Text = Math.Round(sliderEscurecer.Value * 100) + "%";
            valorVelocidade.Text = Math.Round(sliderVelocidade.Value * 100) + "%";
            valorAtraso.Text = Math.Round(sliderAtraso.Value) + " ms";
            sliderVelocidade.IsEnabled = checkAnimacoes.IsChecked == true;
            // o tempo de espera so conta nos atalhos com Ctrl
            sliderAtraso.IsEnabled = d.AtalhoComAlt == false;
            valorAtraso.Opacity = d.AtalhoComAlt == false ? 1 : 0.35;
            checkBarraEsconder.IsEnabled = d.BarraTarefas;
            checkBarraMedia.IsEnabled = d.BarraTarefas;
            textoFundoMeu.Text = string.IsNullOrEmpty(d.FundoVideo) ? "Escolher um vídeo..." : Path.GetFileName(d.FundoVideo);
        }

        private void LigarEventos()
        {
            navAparencia.Checked += (o, e) => MostrarPagina(paginaAparencia);
            navAtalho.Checked += (o, e) => MostrarPagina(paginaAtalho);
            navComportamento.Checked += (o, e) => MostrarPagina(paginaComportamento);
            navBarra.Checked += (o, e) => MostrarPagina(paginaBarra);
            navFundo.Checked += (o, e) => MostrarPagina(paginaFundo);
            navSobre.Checked += (o, e) => MostrarPagina(paginaSobre);

            sliderTamanho.ValueChanged += (o, e) => Mudar(() => Definicoes.Atual.Tamanho = Math.Round(sliderTamanho.Value, 2), true);
            sliderFlex.ValueChanged += (o, e) => Mudar(() => Definicoes.Atual.Flexibilidade = Math.Round(sliderFlex.Value, 2), false);
            vidroClaro.Checked += (o, e) => Mudar(() => Definicoes.Atual.Tema = "Claro", true);
            vidroEscuro.Checked += (o, e) => Mudar(() => Definicoes.Atual.Tema = "Escuro", true);
            sliderBrilho.ValueChanged += (o, e) => Mudar(() => Definicoes.Atual.Brilho = Math.Round(sliderBrilho.Value, 2), true);
            sliderDesfoque.ValueChanged += (o, e) => Mudar(() => Definicoes.Atual.Desfoque = Math.Round(sliderDesfoque.Value), true);
            sliderRefracao.ValueChanged += (o, e) => Mudar(() => Definicoes.Atual.Refracao = Math.Round(sliderRefracao.Value), true);
            sliderEscurecer.ValueChanged += (o, e) => Mudar(() => Definicoes.Atual.EscurecerFundo = Math.Round(sliderEscurecer.Value, 2), false);
            checkAnimacoes.Click += (o, e) => Mudar(() => Definicoes.Atual.Animacoes = checkAnimacoes.IsChecked == true, false);
            sliderVelocidade.ValueChanged += (o, e) => Mudar(() => Definicoes.Atual.VelocidadeAnimacao = Math.Round(sliderVelocidade.Value, 2), false);

            atalhoAltQ.Checked += (o, e) => Mudar(() => Definicoes.Atual.Atalho = "AltQ", false);
            atalhoAltTab.Checked += (o, e) => Mudar(() => Definicoes.Atual.Atalho = "AltTab", false);
            atalhoCtrlAlt.Checked += (o, e) => Mudar(() => Definicoes.Atual.Atalho = "CtrlAlt", false);
            atalhoCtrlWin.Checked += (o, e) => Mudar(() => Definicoes.Atual.Atalho = "CtrlWin", false);
            atalhoCtrlShift.Checked += (o, e) => Mudar(() => Definicoes.Atual.Atalho = "CtrlShift", false);
            sliderAtraso.ValueChanged += (o, e) => Mudar(() => Definicoes.Atual.AtrasoAbrir = (int)(Math.Round(sliderAtraso.Value / 10) * 10), false);

            checkPrevisoes.Click += (o, e) => Mudar(() => Definicoes.Atual.MostrarPrevisoes = checkPrevisoes.IsChecked == true, false);
            checkMedia.Click += (o, e) => Mudar(() => Definicoes.Atual.MostrarMedia = checkMedia.IsChecked == true, false);
            checkIniciar.Click += (o, e) => Mudar(() =>
            {
                Definicoes.Atual.IniciarComWindows = checkIniciar.IsChecked == true;
                Definicoes.AplicarIniciarComWindows(Definicoes.Atual.IniciarComWindows);
            }, false);

            checkBarra.Click += (o, e) => Mudar(() => Definicoes.Atual.BarraTarefas = checkBarra.IsChecked == true, false);
            checkBarraEsconder.Click += (o, e) => Mudar(() => Definicoes.Atual.BarraEsconder = checkBarraEsconder.IsChecked == true, false);
            checkBarraMedia.Click += (o, e) => Mudar(() => Definicoes.Atual.BarraMedia = checkBarraMedia.IsChecked == true, false);

            checkFundo.Click += (o, e) => Mudar(() => Definicoes.Atual.FundoAnimado = checkFundo.IsChecked == true, false);
            fundoBuraco.Click += (o, e) => MudarFundo("");
            fundoMeu.Click += (o, e) => EscolherVideo();
            botaoFundoTentar.Click += (o, e) => FundoAnimado.Recomecar();

            checkAtualizar.Click += (o, e) =>
            {
                Mudar(() => Definicoes.Atual.AtualizarSozinho = checkAtualizar.IsChecked == true, false);
                Atualizador.AoMudarOpcao();
            };
            botaoAtualizar.Click += (o, e) =>
            {
                if (Atualizador.Pronta != null)
                {
                    Atualizador.AtualizarAgora();
                }
                else
                {
                    Atualizador.Procurar();
                }
            };

            botaoTestar.Click += (o, e) => App.AbrirAnelFixo();
            botaoRegisto.Click += (o, e) => Acoes.Abrir(Registo.Ficheiro);
            botaoGitHub.Click += (o, e) => Acoes.Abrir(EnderecoGitHub);
            botaoRepor.Click += (o, e) =>
            {
                Definicoes.Repor();
                CarregarValores();
                PedirReconstrucao();
            };
        }

        // Linha "Atualizacoes" da pagina Sobre
        private void AtualizarVersao()
        {
            textoAtualizar.Text = Atualizador.Estado;
            botaoAtualizar.Content = Atualizador.Pronta != null ? "Atualizar agora" : "Procurar";
            botaoAtualizar.IsEnabled = Atualizador.AProcurar == false;
        }

        // Linha "Estado" da pagina Fundo animado
        private void AtualizarFundo()
        {
            textoFundo.Text = FundoAnimado.Estado;
            botaoFundoTentar.Visibility = FundoAnimado.PodeTentar ? Visibility.Visible : Visibility.Collapsed;
        }

        private void EscolherVideo()
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Title = "Escolher o vídeo do fundo";
            d.Filter = "Vídeos|*.mp4;*.m4v;*.mov;*.mkv;*.webm;*.wmv;*.avi|Todos os ficheiros|*.*";
            if (d.ShowDialog(this) == true)
            {
                MudarFundo(d.FileName);
            }
            else
            {
                // cancelou: fica o que estava
                CarregarValores();
            }
        }

        // Escolher um video tambem liga o fundo
        private void MudarFundo(string video)
        {
            Definicoes.Atual.FundoVideo = video;
            Definicoes.Atual.FundoAnimado = true;
            Definicoes.AvisarMudanca();
            CarregarValores();
        }

        private void Mudar(Action mudanca, bool reconstruir)
        {
            if (aCarregar == true)
            {
                return;
            }
            mudanca();
            Definicoes.AvisarMudanca();
            AtualizarTextos();
            if (reconstruir == true)
            {
                PedirReconstrucao();
            }
        }

        // A lista de teclas que funcionam com o anel aberto (pagina Atalho)
        private void CriarListaDeTeclas()
        {
            string[,] linhas =
            {
                { "Esc", "Fechar sem escolher nada (ou clicar fora do anel)" },
                { "← →", "Passar de app (também com a roda do rato)" },
                { "↑ ↓", "Escolher uma das janelas da app" },
                { "Enter", "Abrir o que está escolhido" },
                { "Botão direito", "Fixar a app no anel ou fechar janelas" },
                { "Botão do meio", "Num cartão: fechar essa janela" },
            };
            for (int i = 0; i < linhas.GetLength(0); i++)
            {
                DockPanel linha = new DockPanel();
                linha.Margin = new Thickness(0, 5, 0, 5);

                Border tecla = new Border();
                tecla.Style = (Style)FindResource("Tecla");
                tecla.Margin = new Thickness(0);
                tecla.MinWidth = 44;
                TextBlock textoTecla = new TextBlock();
                textoTecla.Style = (Style)FindResource("TextoTecla");
                textoTecla.Text = linhas[i, 0];
                textoTecla.HorizontalAlignment = HorizontalAlignment.Center;
                tecla.Child = textoTecla;
                Grid caixaTecla = new Grid();
                caixaTecla.Width = 120;
                caixaTecla.Children.Add(tecla);
                tecla.HorizontalAlignment = HorizontalAlignment.Left;
                DockPanel.SetDock(caixaTecla, Dock.Left);
                linha.Children.Add(caixaTecla);

                TextBlock explicacao = new TextBlock();
                explicacao.Style = (Style)FindResource("TextoSuave");
                explicacao.FontSize = 13;
                explicacao.VerticalAlignment = VerticalAlignment.Center;
                explicacao.Text = linhas[i, 1];
                linha.Children.Add(explicacao);
                listaTeclas.Children.Add(linha);
            }
        }




        //Pre-visualizacao ao vivo
        //------------------------------------------------------------------

        private void PedirReconstrucao()
        {
            reconstruirDepois.Stop();
            reconstruirDepois.Start();
        }

        private void ReconstruirPrevia()
        {
            double w = telaPrevia.ActualWidth;
            double h = telaPrevia.ActualHeight;
            if (w < 50 || h < 50)
            {
                return;
            }
            try
            {
                // fundo: o papel de parede, cortado a medida da caixa
                if (papelOriginal == null)
                {
                    papelOriginal = CarregarPapelDeParede();
                }
                BitmapSource fundo = CortarParaCaber(papelOriginal, w, h);
                double escalaImagem = fundo.PixelWidth / w;
                BitmapSource fundoDesfocado = CapturaEcra.Desfocar(fundo, Definicoes.Atual.Desfoque * escalaImagem);

                int selecionadoAntes = anelPrevia != null ? anelPrevia.Selecionado : 0;
                telaPrevia.Children.Clear();
                imagemPapel = new Image();
                imagemPapel.Source = fundo;
                imagemPapel.Width = w;
                imagemPapel.Height = h;
                imagemPapel.Stretch = Stretch.Fill;
                telaPrevia.Children.Add(imagemPapel);

                // o anel: cabe na caixa e cresce com o Tamanho
                double fator = h * 0.40 / 200 * Definicoes.Atual.Tamanho;
                fator = Util.Limitar(fator, 0.25, h * 0.47 / 200);
                anelPrevia = new AnelVisual();
                anelPrevia.Construir(ItensDeDemonstracao(), new Point(w / 2, h / 2), fator);
                anelPrevia.DefinirFundo(fundo, fundoDesfocado, w, h);
                telaPrevia.Children.Add(anelPrevia);
                anelPrevia.Selecionar(Math.Max(0, Math.Min(selecionadoAntes, anelPrevia.Itens.Count - 1)), true);
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "ReconstruirPrevia");
            }
        }

        // As apps abertas (ate 6) ou, se houver poucas, exemplos
        private List<ItemAnel> ItensDeDemonstracao()
        {
            List<ItemAnel> itens = new List<ItemAnel>();
            try
            {
                foreach (GrupoApp g in ListaJanelas.ObterGrupos())
                {
                    if (itens.Count >= 6)
                    {
                        break;
                    }
                    ItemAnel i = new ItemAnel();
                    i.Nome = g.Nome;
                    i.Subtitulo = g.Janelas.Count > 0 ? g.Janelas[0].Titulo : "";
                    i.Icone = Icones.DoGrupo(g);
                    i.Glifo = Tema.IconeApp;
                    i.NumeroJanelas = g.Janelas.Count;
                    itens.Add(i);
                }
            }
            catch
            {
            }
            string[] nomes = { "Explorador", "Navegador", "Bloco de Notas", "Terminal", "Música", "Definições" };
            string[] subs = { "Documentos", "Página inicial", "Ideias.txt", "PowerShell", "A tocar", "Sistema" };
            string[] glifos = { Tema.IconePasta, Tema.IconeWeb, Tema.IconeColar, Tema.IconeTerminal, Tema.IconePlay, Tema.IconeDefinicoes };
            int k = 0;
            while (itens.Count < 6 && k < nomes.Length)
            {
                ItemAnel i = new ItemAnel();
                i.Nome = nomes[k];
                i.Subtitulo = subs[k];
                i.Glifo = glifos[k];
                itens.Add(i);
                k++;
            }
            return itens;
        }

        internal static BitmapSource CarregarPapelDeParede()
        {
            try
            {
                // com o buraco negro ligado, e ele que se ve na area de trabalho
                if (Definicoes.Atual.FundoAnimado == true && string.IsNullOrEmpty(Definicoes.Atual.FundoVideo) == true)
                {
                    BitmapImage buraco = new BitmapImage(new Uri("pack://application:,,,/Recursos/buraco-negro.jpg"));
                    buraco.Freeze();
                    return buraco;
                }
                StringBuilder sb = new StringBuilder(1024);
                if (Win32.SystemParametersInfo(Win32.SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0) == true)
                {
                    string caminho = sb.ToString();
                    if (string.IsNullOrWhiteSpace(caminho) == false && File.Exists(caminho) == true)
                    {
                        BitmapImage img = new BitmapImage();
                        img.BeginInit();
                        img.CacheOption = BitmapCacheOption.OnLoad;
                        // a caixa tem ~700 px de largura: nao vale a pena ler a imagem maior
                        img.DecodePixelWidth = 1200;
                        img.UriSource = new Uri(caminho);
                        img.EndInit();
                        img.Freeze();
                        return img;
                    }
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "CarregarPapelDeParede");
            }
            return FundoGerado();
        }

        // Fundo com "manchas" de luz (para quando nao ha papel de parede em ficheiro)
        private static BitmapSource FundoGerado()
        {
            int w = 1000, h = 420;
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(6, 18, 32), Color.FromRgb(4, 6, 22), 90), null, new Rect(0, 0, w, h));
                Color[] cores = { Color.FromRgb(94, 234, 212), Color.FromRgb(56, 189, 248), Color.FromRgb(99, 102, 241), Color.FromRgb(20, 120, 200) };
                Random aleatorio = new Random(7);
                for (int i = 0; i < 9; i++)
                {
                    Color c = cores[i % cores.Length];
                    RadialGradientBrush b = new RadialGradientBrush(Color.FromArgb(170, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
                    double x = aleatorio.Next(-100, w);
                    double y = aleatorio.Next(-60, h);
                    double r = aleatorio.Next(120, 300);
                    dc.DrawEllipse(b, null, new Point(x, y), r * 1.6, r * 0.6);
                }
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        // Corta a imagem para ter a mesma proporcao da caixa (como "preencher")
        internal static BitmapSource CortarParaCaber(BitmapSource origem, double w, double h)
        {
            double proporcao = w / h;
            int pw = origem.PixelWidth;
            int ph = origem.PixelHeight;
            int cw = pw;
            int ch = ph;
            if (pw / (double)ph > proporcao)
            {
                cw = Math.Max(1, (int)(ph * proporcao));
            }
            else
            {
                ch = Math.Max(1, (int)(pw / proporcao));
            }
            CroppedBitmap cortada = new CroppedBitmap(origem, new Int32Rect((pw - cw) / 2, (ph - ch) / 2, cw, ch));
            cortada.Freeze();
            return cortada;
        }

        private void AoDesenhar(object sender, EventArgs e)
        {
            if (anelPrevia == null)
            {
                return;
            }
            RenderingEventArgs re = e as RenderingEventArgs;
            TimeSpan agora = re != null ? re.RenderingTime : TimeSpan.FromTicks(DateTime.Now.Ticks);
            if (agora == ultimoTempo)
            {
                return;
            }
            double dt = ultimoTempo == TimeSpan.Zero ? 1.0 / 60 : (agora - ultimoTempo).TotalSeconds;
            ultimoTempo = agora;
            dt = Util.Limitar(dt, 0, 0.05);
            tempo += dt;

            // sem mexer no rato: o anel vai mudando sozinho (para se ver o efeito liquido)
            if (tempo - ultimaInteracao > 2.5 && tempo - ultimaTrocaAuto > 1.6 && anelPrevia.Itens.Count > 1)
            {
                ultimaTrocaAuto = tempo;
                anelPrevia.Selecionar((anelPrevia.Selecionado + 1) % anelPrevia.Itens.Count);
            }

            anelPrevia.Passo(dt);
            anelPrevia.AlinharFundo(telaPrevia);
        }

        private void AoMexerNaPrevia(object sender, MouseEventArgs e)
        {
            if (anelPrevia == null)
            {
                return;
            }
            int i = anelPrevia.ItemNoPonto(e.GetPosition(telaPrevia));
            if (i >= 0)
            {
                anelPrevia.Selecionar(i);
                ultimaInteracao = tempo;
            }
        }

        private void AoRodarNaPrevia(object sender, MouseWheelEventArgs e)
        {
            if (anelPrevia == null || anelPrevia.Itens.Count == 0)
            {
                return;
            }
            int n = anelPrevia.Itens.Count;
            int i = anelPrevia.Selecionado < 0 ? 0 : anelPrevia.Selecionado;
            i = ((i + (e.Delta > 0 ? -1 : 1)) % n + n) % n;
            anelPrevia.Selecionar(i);
            ultimaInteracao = tempo;
            e.Handled = true;
        }
    }
}
