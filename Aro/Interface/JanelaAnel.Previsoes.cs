using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Aro.Animacao;
using Aro.Janelas;
using Aro.Nativo;
using Aro.Vidro;

namespace Aro.Interface
{
    // Cartoes com as janelas da app escolhida, para se ver qual e qual.
    //  - Janela visivel: pre-visualizacao AO VIVO (o proprio Windows desenha-a dentro do cartao).
    //  - Janela minimizada: a ultima fotografia guardada (CacheMiniaturas).
    // Os cartoes ficam por cima do anel; se nao houver espaco, ao lado.
    public partial class JanelaAnel
    {
        private class CartaoPrevisao
        {
            public JanelaAberta Janela;
            public GrupoApp Grupo;
            public bool NovaJanela;
            public PainelVidro Visual;
            public Border Area;
            public Border Realce;
            public ScaleTransform Escalar;
            public Point Origem;
            public Point Destino;
            public double Largura;
            public double Altura;
            public Mola Entrada = new Mola(0, 650, 42);
            public Mola Hover = new Mola(0, 900, 55);
            public double Atraso;
            public IntPtr Miniatura = IntPtr.Zero;
            public double FonteLargura;
            public double FonteAltura;
            // o que foi enviado ao Windows da ultima vez (so se volta a enviar se mudar)
            public Win32.RECT UltimoDestino;
            public byte UltimaOpacidade;
            public bool UltimoVisivel;
            public bool JaEnviado = false;
        }

        private List<CartaoPrevisao> cartoes = new List<CartaoPrevisao>();
        private ItemAnel appComPrevisoes = null;
        private ItemAnel appEmEspera = null;
        private double esperaDesde = 0;
        private double previsoesDesde = 0;




        //Quando abrir
        //------------------------------------------------------------------

        // A cada frame: quando a app escolhida muda (e fica escolhida um instante), mostra as janelas dela
        private void VerificarPrevisoes()
        {
            if (anel == null || Definicoes.Atual.MostrarPrevisoes == false)
            {
                return;
            }
            // a escolher um botao da barra ou uma ferramenta: os cartoes ficam como estao
            if (alvoAtual is BotaoBarra || alvoAtual is ItemLinha)
            {
                return;
            }
            ItemAnel app = anel.ItemSelecionado;
            if (app == appComPrevisoes)
            {
                appEmEspera = null;
                return;
            }
            if (app != appEmEspera)
            {
                // a escolha mudou: tirar os cartoes da app anterior e esperar um bocadinho
                FecharPrevisoes();
                appEmEspera = app;
                esperaDesde = tempoAberto;
                return;
            }
            if (tempoAberto - esperaDesde >= 0.08)
            {
                appEmEspera = null;
                AbrirPrevisoes(app);
            }
        }




        //Abrir / fechar
        //------------------------------------------------------------------

        private void AbrirPrevisoes(ItemAnel app)
        {
            FecharPrevisoes();
            appComPrevisoes = app;
            previsoesDesde = tempoAberto;
            GrupoApp g = app != null ? app.Dados as GrupoApp : null;
            if (g == null || g.Aberta == false)
            {
                return;
            }

            // tamanho base de cada cartao (depois e encolhido para caber)
            List<JanelaAberta> janelas = g.Janelas;
            int n = Math.Min(janelas.Count, 12);
            bool nova = PodeAbrirNova(g);
            int total = n + (nova ? 1 : 0);
            double k;
            bool porCima;
            int linhasOuColunas;
            EscolherArrumacao(total, out k, out porCima, out linhasOuColunas);

            double largura = 264 * k;
            double alturaArea = 158 * k;
            double altura = alturaArea + 44 * k;
            for (int i = 0; i < n; i++)
            {
                cartoes.Add(CriarCartao(janelas[i], g, largura, altura, alturaArea, k));
            }
            if (nova == true)
            {
                cartoes.Add(CriarCartaoNova(g, largura, altura, k));
            }

            ArrumarCartoes(k, porCima, linhasOuColunas);

            // os cartoes saem do icone da app no anel
            Point origem = centro;
            int indice = anel.Itens.IndexOf(app);
            if (indice >= 0)
            {
                double a = (-90 + indice * 360.0 / anel.Itens.Count) * Math.PI / 180;
                double meio = (anel.R + anel.r) / 2;
                origem = new Point(centro.X + Math.Cos(a) * meio, centro.Y + Math.Sin(a) * meio);
            }

            for (int i = 0; i < cartoes.Count; i++)
            {
                CartaoPrevisao c = cartoes[i];
                c.Origem = new Point(origem.X - c.Largura / 2, origem.Y - c.Altura / 2);
                c.Atraso = i * 0.02;
                c.Entrada.Saltar(0);
                Colocar(c.Visual, c.Origem.X, c.Origem.Y);
                camadaPrevisoes.Children.Add(c.Visual);

                // pre-visualizacao ao vivo (o DWM desenha a janela dentro da nossa).
                // Nas minimizadas o Windows as vezes ainda tem a ultima imagem: se o tamanho
                // que ele da for o de uma janela a serio, usa-se; se for so a barrinha
                // de minimizada, fica a fotografia guardada.
                if (c.NovaJanela == false)
                {
                    IntPtr id;
                    if (Win32.DwmRegisterThumbnail(hwnd, c.Janela.Hwnd, out id) == 0)
                    {
                        c.Miniatura = id;
                        Win32.SIZE tamanho;
                        if (Win32.DwmQueryThumbnailSourceSize(id, out tamanho) == 0)
                        {
                            c.FonteLargura = tamanho.cx;
                            c.FonteAltura = tamanho.cy;
                        }
                        bool pequena = c.FonteLargura < 220 || c.FonteAltura < 140;
                        if (c.Janela.Minimizada == true && pequena == true)
                        {
                            Win32.DwmUnregisterThumbnail(id);
                            c.Miniatura = IntPtr.Zero;
                        }
                    }
                }
            }
        }

        private void FecharPrevisoes()
        {
            foreach (CartaoPrevisao c in cartoes)
            {
                if (c.Miniatura != IntPtr.Zero)
                {
                    Win32.DwmUnregisterThumbnail(c.Miniatura);
                    c.Miniatura = IntPtr.Zero;
                }
                if (camadaPrevisoes != null)
                {
                    camadaPrevisoes.Children.Remove(c.Visual);
                }
                RemoverPainel(c.Visual);
            }
            cartoes.Clear();
            appComPrevisoes = null;
            if (alvoAtual is CartaoPrevisao)
            {
                // o cartao escolhido desapareceu: volta a ficar escolhida a app
                alvoAtual = anel != null ? anel.ItemSelecionado : null;
                if (anel != null)
                {
                    anel.DestacarSelecao(true);
                    anel.AtualizarCentro();
                }
            }
        }

        private static bool PodeAbrirNova(GrupoApp g)
        {
            bool exeNormal = g.Caminho != null && ListaJanelas.EhAppDaStore(g.Caminho) == false && File.Exists(g.Caminho);
            return exeNormal || g.Aumid != null;
        }




        //Arrumacao
        //------------------------------------------------------------------

        // Escolhe onde os cartoes cabem maiores: por cima do anel (em linhas) ou ao lado (em colunas)
        private void EscolherArrumacao(int total, out double k, out bool porCima, out int quantas)
        {
            double cw = 264, ch = 202, esp = 14;
            double margem = 16;
            double espacoCima = centro.Y - anel.R - 26 * s - margem;
            double larguraUtil = larguraDip - 2 * margem;
            double espacoLado = larguraDip - (centro.X + anel.R + 26 * s) - margem;
            double alturaUtil = alturaDip - 2 * margem;

            double melhorK = 0;
            bool melhorCima = true;
            int melhorN = 1;
            for (int linhas = 1; linhas <= 3; linhas++)
            {
                int porLinha = (int)Math.Ceiling(total / (double)linhas);
                double kl = Math.Min((larguraUtil - (porLinha - 1) * esp) / (porLinha * cw),
                                     (espacoCima - (linhas - 1) * esp) / (linhas * ch));
                if (kl > melhorK + 0.001)
                {
                    melhorK = kl;
                    melhorCima = true;
                    melhorN = linhas;
                }
            }
            for (int colunas = 1; colunas <= 3; colunas++)
            {
                int porColuna = (int)Math.Ceiling(total / (double)colunas);
                double kc = Math.Min((espacoLado - (colunas - 1) * esp) / (colunas * cw),
                                     (alturaUtil - (porColuna - 1) * esp) / (porColuna * ch));
                if (kc > melhorK + 0.05)
                {
                    melhorK = kc;
                    melhorCima = false;
                    melhorN = colunas;
                }
            }
            k = Util.Limitar(melhorK, 0.4, Math.Max(0.4, Math.Min(1.15, s * 1.05)));
            porCima = melhorCima;
            quantas = melhorN;
        }

        private void ArrumarCartoes(double k, bool porCima, int quantas)
        {
            if (cartoes.Count == 0)
            {
                return;
            }
            double esp = 14 * Math.Min(1, k);
            double margem = 16;
            int total = cartoes.Count;
            if (porCima == true)
            {
                int porLinha = (int)Math.Ceiling(total / (double)quantas);
                double alturaLinha = 0;
                foreach (CartaoPrevisao c in cartoes)
                {
                    alturaLinha = Math.Max(alturaLinha, c.Altura);
                }
                // a linha 0 e a mais perto do anel; as outras vao para cima
                double yBase = centro.Y - anel.R - 26 * s - alturaLinha;
                for (int linha = 0; linha < quantas; linha++)
                {
                    int inicio = linha * porLinha;
                    int fim = Math.Min(total, inicio + porLinha);
                    if (inicio >= fim)
                    {
                        break;
                    }
                    double larguraLinha = 0;
                    for (int i = inicio; i < fim; i++)
                    {
                        larguraLinha += cartoes[i].Largura;
                    }
                    larguraLinha += esp * (fim - inicio - 1);
                    double x = Util.Limitar(centro.X - larguraLinha / 2, margem, Math.Max(margem, larguraDip - larguraLinha - margem));
                    double y = Math.Max(margem, yBase - linha * (alturaLinha + esp));
                    for (int i = inicio; i < fim; i++)
                    {
                        cartoes[i].Destino = new Point(x, y);
                        x += cartoes[i].Largura + esp;
                    }
                }
            }
            else
            {
                int porColuna = (int)Math.Ceiling(total / (double)quantas);
                double larguraColuna = cartoes[0].Largura;
                double xBase = centro.X + anel.R + 26 * s;
                for (int coluna = 0; coluna < quantas; coluna++)
                {
                    int inicio = coluna * porColuna;
                    int fim = Math.Min(total, inicio + porColuna);
                    if (inicio >= fim)
                    {
                        break;
                    }
                    double alturaColuna = 0;
                    for (int i = inicio; i < fim; i++)
                    {
                        alturaColuna += cartoes[i].Altura;
                    }
                    alturaColuna += esp * (fim - inicio - 1);
                    double x = Math.Min(xBase + coluna * (larguraColuna + esp), larguraDip - larguraColuna - margem);
                    double y = Util.Limitar(centro.Y - alturaColuna / 2, margem, Math.Max(margem, alturaDip - alturaColuna - margem));
                    for (int i = inicio; i < fim; i++)
                    {
                        cartoes[i].Destino = new Point(x, y);
                        y += cartoes[i].Altura + esp;
                    }
                }
            }
        }




        //Cartoes
        //------------------------------------------------------------------

        private CartaoPrevisao CriarCartao(JanelaAberta j, GrupoApp g, double largura, double altura, double alturaArea, double k)
        {
            CartaoPrevisao c = new CartaoPrevisao();
            c.Janela = j;
            c.Grupo = g;
            c.Largura = largura;
            c.Altura = altura;

            PainelVidro v = NovoPainel(18 * k);
            v.Width = largura;
            v.Height = altura;
            v.Margem = 18;
            v.AplicarAparencia();
            v.IsHitTestVisible = false;

            c.Realce = new Border();
            c.Realce.CornerRadius = new CornerRadius(18 * k);
            c.Realce.Background = Tema.PincelRealce;
            c.Realce.BorderBrush = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
            c.Realce.BorderThickness = new Thickness(1.5);
            c.Realce.Opacity = 0;
            v.Children.Add(c.Realce);

            Grid conteudo = new Grid();
            conteudo.RowDefinitions.Add(new RowDefinition() { Height = new GridLength(alturaArea) });
            conteudo.RowDefinitions.Add(new RowDefinition() { Height = new GridLength(1, GridUnitType.Star) });

            c.Area = new Border();
            c.Area.Margin = new Thickness(10 * k, 10 * k, 10 * k, 0);
            c.Area.CornerRadius = new CornerRadius(10 * k);
            c.Area.ClipToBounds = true;
            c.Area.Background = Tema.Congelar(new SolidColorBrush(Color.FromArgb(46, 0, 0, 0)));

            // janela minimizada: a ultima fotografia (ou o icone, se ainda nao houver)
            if (j.Minimizada == true)
            {
                Grid g2 = new Grid();
                BitmapSource foto = CacheMiniaturas.Obter(j.Hwnd);
                if (foto != null)
                {
                    Image img = new Image();
                    img.Source = foto;
                    img.Stretch = Stretch.Uniform;
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    g2.Children.Add(img);
                }
                else if (g.Icone != null)
                {
                    Image img = new Image();
                    img.Source = g.Icone;
                    img.Width = 46 * k;
                    img.Height = 46 * k;
                    img.HorizontalAlignment = HorizontalAlignment.Center;
                    img.VerticalAlignment = VerticalAlignment.Center;
                    g2.Children.Add(img);
                }
                c.Area.Child = g2;
            }
            Grid.SetRow(c.Area, 0);
            conteudo.Children.Add(c.Area);

            DockPanel titulo = new DockPanel();
            titulo.Margin = new Thickness(13 * k, 0, 13 * k, 2 * k);
            titulo.VerticalAlignment = VerticalAlignment.Center;
            if (g.Icone != null)
            {
                Image mini = new Image();
                mini.Source = g.Icone;
                mini.Width = 17 * k;
                mini.Height = 17 * k;
                mini.Margin = new Thickness(0, 0, 8 * k, 0);
                DockPanel.SetDock(mini, Dock.Left);
                titulo.Children.Add(mini);
            }
            if (j.Minimizada == true)
            {
                Border etiqueta = new Border();
                etiqueta.CornerRadius = new CornerRadius(7 * k);
                etiqueta.Background = Tema.PincelRealce;
                etiqueta.Padding = new Thickness(7 * k, 2 * k, 7 * k, 3 * k);
                etiqueta.Margin = new Thickness(8 * k, 0, 0, 0);
                etiqueta.VerticalAlignment = VerticalAlignment.Center;
                etiqueta.Child = Texto("Minimizada", 10 * k, true, false);
                DockPanel.SetDock(etiqueta, Dock.Right);
                titulo.Children.Add(etiqueta);
            }
            TextBlock texto = Texto(j.Titulo, 12.5 * k);
            texto.VerticalAlignment = VerticalAlignment.Center;
            titulo.Children.Add(texto);
            Grid.SetRow(titulo, 1);
            conteudo.Children.Add(titulo);
            v.Children.Add(conteudo);

            c.Escalar = new ScaleTransform(0.5, 0.5);
            v.RenderTransformOrigin = new Point(0.5, 0.5);
            v.RenderTransform = c.Escalar;
            v.Opacity = 0;
            c.Visual = v;
            return c;
        }

        private CartaoPrevisao CriarCartaoNova(GrupoApp g, double largura, double altura, double k)
        {
            CartaoPrevisao c = new CartaoPrevisao();
            c.Grupo = g;
            c.NovaJanela = true;
            c.Largura = largura;
            c.Altura = altura;

            PainelVidro v = NovoPainel(18 * k);
            v.Width = largura;
            v.Height = altura;
            v.Margem = 18;
            v.AplicarAparencia();
            v.IsHitTestVisible = false;

            c.Realce = new Border();
            c.Realce.CornerRadius = new CornerRadius(18 * k);
            c.Realce.Background = Tema.PincelRealce;
            c.Realce.BorderBrush = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
            c.Realce.BorderThickness = new Thickness(1.5);
            c.Realce.Opacity = 0;
            v.Children.Add(c.Realce);

            StackPanel sp = new StackPanel();
            sp.HorizontalAlignment = HorizontalAlignment.Center;
            sp.VerticalAlignment = VerticalAlignment.Center;
            TextBlock mais = Glifo(Tema.IconeAdicionar, 26 * k);
            sp.Children.Add(mais);
            TextBlock texto = Texto("Nova janela", 13 * k, false, true);
            texto.HorizontalAlignment = HorizontalAlignment.Center;
            texto.Margin = new Thickness(0, 10 * k, 0, 0);
            sp.Children.Add(texto);
            v.Children.Add(sp);

            c.Escalar = new ScaleTransform(0.5, 0.5);
            v.RenderTransformOrigin = new Point(0.5, 0.5);
            v.RenderTransform = c.Escalar;
            v.Opacity = 0;
            c.Visual = v;
            return c;
        }




        //Animacao e pre-visualizacoes ao vivo
        //------------------------------------------------------------------

        private void PassoPrevisoes(double dt)
        {
            double desde = tempoAberto - previsoesDesde;
            foreach (CartaoPrevisao c in cartoes)
            {
                if (desde >= c.Atraso)
                {
                    c.Entrada.Alvo = 1;
                }
                AvancarMola(c.Entrada, dt);
                AvancarMola(c.Hover, dt);
                double e = c.Entrada.Valor;
                Colocar(c.Visual, c.Origem.X + (c.Destino.X - c.Origem.X) * e, c.Origem.Y + (c.Destino.Y - c.Origem.Y) * e);
                double escalaCartao = (0.5 + 0.5 * e) * (1 + 0.04 * c.Hover.Valor);
                c.Escalar.ScaleX = escalaCartao;
                c.Escalar.ScaleY = escalaCartao;
                c.Visual.Opacity = Util.Limitar(e * 1.4, 0, 1);
                c.Realce.Opacity = Util.Limitar(c.Hover.Valor, 0, 1);
            }
        }

        // Posiciona as pre-visualizacoes do DWM em cima dos cartoes (a cada frame)
        private void AtualizarMiniaturas()
        {
            foreach (CartaoPrevisao c in cartoes)
            {
                if (c.Miniatura == IntPtr.Zero)
                {
                    continue;
                }
                Rect b = RetanguloDe(c.Area);
                if (b.IsEmpty == true)
                {
                    continue;
                }
                // manter a proporcao da janela
                double x = b.X, y = b.Y, w = b.Width, h = b.Height;
                if (c.FonteLargura > 0 && c.FonteAltura > 0)
                {
                    double f = Math.Min(b.Width / c.FonteLargura, b.Height / c.FonteAltura);
                    w = c.FonteLargura * f;
                    h = c.FonteAltura * f;
                    x = b.X + (b.Width - w) / 2;
                    y = b.Y + (b.Height - h) / 2;
                }
                double opacidade = Util.Limitar(c.Visual.Opacity, 0, 1);
                Win32.DWM_THUMBNAIL_PROPERTIES p = new Win32.DWM_THUMBNAIL_PROPERTIES();
                p.dwFlags = Win32.DWM_TNP_RECTDESTINATION | Win32.DWM_TNP_VISIBLE | Win32.DWM_TNP_OPACITY | Win32.DWM_TNP_SOURCECLIENTAREAONLY;
                p.rcDestination.Left = (int)Math.Round(x * escala);
                p.rcDestination.Top = (int)Math.Round(y * escala);
                p.rcDestination.Right = (int)Math.Round((x + w) * escala);
                p.rcDestination.Bottom = (int)Math.Round((y + h) * escala);
                p.opacity = (byte)Math.Round(255 * opacidade);
                p.fVisible = visivel == true && menuAberto == false && opacidade > 0.02 && modo != ModoPesquisa;
                p.fSourceClientAreaOnly = false;

                // so incomodar o Windows quando alguma coisa mudou (parado = zero trabalho)
                bool igual = c.JaEnviado == true && c.UltimoVisivel == p.fVisible && c.UltimaOpacidade == p.opacity
                    && c.UltimoDestino.Left == p.rcDestination.Left && c.UltimoDestino.Top == p.rcDestination.Top
                    && c.UltimoDestino.Right == p.rcDestination.Right && c.UltimoDestino.Bottom == p.rcDestination.Bottom;
                if (igual == true)
                {
                    continue;
                }
                c.JaEnviado = true;
                c.UltimoVisivel = p.fVisible;
                c.UltimaOpacidade = p.opacity;
                c.UltimoDestino = p.rcDestination;
                Win32.DwmUpdateThumbnailProperties(c.Miniatura, ref p);
            }
        }

        // Botao do meio / menu: fecha uma janela e atualiza os cartoes
        private void FecharJanelaDoCartao(CartaoPrevisao c)
        {
            Acoes.FecharJanela(c.Janela.Hwnd);
            c.Grupo.Janelas.Remove(c.Janela);
            ItemAnel app = appComPrevisoes;
            if (c.Grupo.Janelas.Count == 0 || app == null)
            {
                ReconstruirDepois(350);
                return;
            }
            AbrirPrevisoes(app);
            foreach (CartaoPrevisao novo in cartoes)
            {
                novo.Entrada.Saltar(1);
            }
        }

        private void ReconstruirDepois(int ms)
        {
            DispatcherTimer t = new DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(ms);
            t.Tick += (o, e) =>
            {
                t.Stop();
                if (modo != ModoFechado)
                {
                    ReconstruirAnel();
                }
            };
            t.Start();
        }

        // Volta a ler as janelas e constroi tudo outra vez (depois de fixar / fechar algo),
        // mantendo a mesma app escolhida
        private void ReconstruirAnel()
        {
            if (modo == ModoFechado || captura == null)
            {
                return;
            }
            GrupoApp antes = anel != null && anel.ItemSelecionado != null ? anel.ItemSelecionado.Dados as GrupoApp : null;
            string chaveAntes = antes != null ? antes.Chave : null;
            grupos = ListaJanelas.ObterGrupos();
            foreach (GrupoApp g in grupos)
            {
                g.Icone = Icones.JaCarregado(g);
            }
            ConstruirTudo();
            CarregarIconesQueFaltam();
            alvoAtual = null;
            int i = 0;
            for (int k = 0; k < itensAnel.Count; k++)
            {
                GrupoApp g = itensAnel[k].Dados as GrupoApp;
                if (g != null && chaveAntes != null && string.Equals(g.Chave, chaveAntes, StringComparison.OrdinalIgnoreCase))
                {
                    i = k;
                }
            }
            if (itensAnel.Count > 0)
            {
                anel.Selecionar(i, true);
                MudarAlvo(itensAnel[i]);
            }
            entradaBarra.Saltar(1);
            if (modo == ModoPesquisa || modo == ModoContaGotas)
            {
                MudarParaFixo();
            }
        }
    }
}
