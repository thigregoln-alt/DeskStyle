using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aro.Animacao;
using Aro.Janelas;
using Aro.Media;
using Aro.Nativo;
using Aro.Vidro;

namespace Aro.Interface
{
    // Barra de vidro por baixo do anel: Pesquisar, Ferramentas, Personalizar
    // e (se houver musica a tocar) anterior / play / seguinte.
    // Por baixo dela abre a "linha" de ferramentas (ou das apps que nao couberam no anel).
    public partial class JanelaAnel
    {
        private const int BotaoPesquisa = 0;
        private const int BotaoFerramentas = 1;
        private const int BotaoDefinicoes = 2;
        private const int BotaoMedia = 3;

        private const int LinhaNenhuma = 0;
        private const int LinhaFerramentas = 1;
        private const int LinhaMais = 2;

        private class BotaoBarra
        {
            public int Tipo;
            public string Nome;
            public Border Visual;
            public Rect Area = Rect.Empty;
            public Action<bool> Acao;      // bool = foi ao soltar o Alt
        }

        private class ItemLinha
        {
            public string Nome;
            public string Glifo;
            public ImageSource Icone;
            public Action Acao;
            public PainelVidro Visual;
            public ScaleTransform Escalar;
            public Point CentroFinal;
            public double Diametro;
            public Mola Entrada = new Mola(0, 700, 42);
            public Mola Escala = new Mola(1, 900, 50);
            public double Atraso;
        }

        private List<BotaoBarra> botoesBarra = new List<BotaoBarra>();
        private PainelVidro barra;
        private ScaleTransform escalaBarra;
        private Mola entradaBarra = new Mola(0, 700, 44);
        private TextBlock glifoPlayBarra;
        private Point posicaoBarra;

        private List<ItemLinha> itensLinha = new List<ItemLinha>();
        private int tipoLinha = LinhaNenhuma;
        private bool linhaFixa = false;
        private double linhaDesde = 0;




        //Barra
        //------------------------------------------------------------------

        private void ConstruirBarra()
        {
            botoesBarra.Clear();
            barra = NovoPainel(26 * s);
            barra.Height = 52 * s;
            barra.Margem = 20;
            barra.LarguraCurva = 22 * s;
            barra.AplicarAparencia();
            barra.IsHitTestVisible = false;

            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.Margin = new Thickness(5 * s, 0, 5 * s, 0);

            sp.Children.Add(NovoBotao(BotaoPesquisa, "Pesquisar", Tema.IconePesquisa, (soltar) => AbrirPesquisa("")));
            sp.Children.Add(NovoBotao(BotaoFerramentas, "Ferramentas", Tema.IconeFerramentas, (soltar) =>
            {
                MudarParaFixo();
                AbrirLinha(LinhaFerramentas, true);
            }));
            sp.Children.Add(NovoBotao(BotaoDefinicoes, "Personalizar o Aro", Tema.IconeDefinicoes, (soltar) => FazerEFechar(() => App.AbrirDefinicoes())));

            // musica a tocar
            if (Definicoes.Atual.MostrarMedia == true && ControloMedia.TemMedia == true)
            {
                Border separador = new Border();
                separador.Width = 1;
                separador.Height = 24 * s;
                separador.Margin = new Thickness(6 * s, 0, 6 * s, 0);
                separador.Background = Tema.PincelSeparador;
                sp.Children.Add(separador);

                sp.Children.Add(NovoBotao(BotaoMedia, "Anterior", Tema.IconeAnterior, (soltar) => AcaoMedia(() => ControloMedia.Anterior(), soltar)));
                Border play = NovoBotao(BotaoMedia, ControloMedia.ATocar ? "Pausa" : "Tocar", ControloMedia.ATocar ? Tema.IconePausa : Tema.IconePlay, (soltar) => AcaoMedia(() =>
                {
                    ControloMedia.ATocar = ControloMedia.ATocar == false;
                    AtualizarBotaoPlay();
                    ControloMedia.PlayPausa();
                }, soltar));
                glifoPlayBarra = play.Child as TextBlock;
                sp.Children.Add(play);
                sp.Children.Add(NovoBotao(BotaoMedia, "Seguinte", Tema.IconeSeguinte, (soltar) => AcaoMedia(() => ControloMedia.Seguinte(), soltar)));

                StackPanel textos = new StackPanel();
                textos.VerticalAlignment = VerticalAlignment.Center;
                textos.Margin = new Thickness(6 * s, 0, 12 * s, 0);
                TextBlock titulo = Texto(ControloMedia.Titulo, 12.5 * s, false, true);
                titulo.MaxWidth = 210 * s;
                TextBlock artista = Texto(ControloMedia.Artista ?? "", 11 * s, true);
                artista.MaxWidth = 210 * s;
                textos.Children.Add(titulo);
                textos.Children.Add(artista);
                sp.Children.Add(textos);
            }
            else
            {
                glifoPlayBarra = null;
            }

            barra.Children.Add(sp);
            barra.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double largura = barra.DesiredSize.Width;
            posicaoBarra = new Point(centro.X - largura / 2, Math.Min(centro.Y + anel.R + 22 * s, alturaDip - 52 * s - 12));
            Colocar(barra, posicaoBarra.X, posicaoBarra.Y);
            escalaBarra = new ScaleTransform(0.85, 0.85);
            barra.RenderTransformOrigin = new Point(0.5, 0);
            barra.RenderTransform = escalaBarra;
            barra.Opacity = 0;
            camadaBarra.Children.Add(barra);
            entradaBarra.Saltar(0);
            entradaBarra.Alvo = 1;
        }

        private Border NovoBotao(int tipo, string nome, string glifo, Action<bool> acao)
        {
            Border b = new Border();
            b.Width = 42 * s;
            b.Height = 42 * s;
            b.CornerRadius = new CornerRadius(21 * s);
            b.Background = Brushes.Transparent;
            b.BorderThickness = new Thickness(1.2);
            b.BorderBrush = Brushes.Transparent;
            TextBlock g = Glifo(glifo, 16 * s);
            b.Child = g;
            BotaoBarra botao = new BotaoBarra();
            botao.Tipo = tipo;
            botao.Nome = nome;
            botao.Visual = b;
            botao.Acao = acao;
            botoesBarra.Add(botao);
            return b;
        }

        // Botoes da musica: com clique o anel fica aberto; ao soltar o Alt, faz e fecha
        private void AcaoMedia(Action acao, bool aoSoltar)
        {
            acao();
            if (aoSoltar == true)
            {
                Fechar(false, true);
            }
            else
            {
                MudarParaFixo();
            }
        }

        private void AtualizarBotaoPlay()
        {
            if (glifoPlayBarra != null)
            {
                glifoPlayBarra.Text = ControloMedia.ATocar ? Tema.IconePausa : Tema.IconePlay;
            }
        }

        private void AoMudarMedia()
        {
            if (modo != ModoFechado)
            {
                AtualizarBotaoPlay();
            }
        }

        private void PassoBarra(double dt)
        {
            if (barra != null)
            {
                if (tempoAberto >= 0.02)
                {
                    AvancarMola(entradaBarra, dt);
                }
                double e = entradaBarra.Valor;
                escalaBarra.ScaleX = 0.85 + 0.15 * e;
                escalaBarra.ScaleY = 0.85 + 0.15 * e;
                barra.Opacity = Util.Limitar(e * 1.3, 0, 1) * (anel != null ? Util.Limitar(anel.Opacidade.Valor, 0, 1) : 1);
                foreach (BotaoBarra b in botoesBarra)
                {
                    bool escolhido = b == alvoAtual;
                    Brush fundo = escolhido ? Tema.PincelRealce : Brushes.Transparent;
                    if (b.Visual.Background != fundo)
                    {
                        b.Visual.Background = fundo;
                        b.Visual.BorderBrush = escolhido ? Tema.PincelSeparador : Brushes.Transparent;
                    }
                    if (e > 0.5)
                    {
                        // a area so muda enquanto a barra esta a entrar
                        if (b.Area.IsEmpty == true || entradaBarra.Parada == false)
                        {
                            b.Area = RetanguloDe(b.Visual);
                        }
                    }
                    else
                    {
                        b.Area = Rect.Empty;
                    }
                }
            }

            double desde = tempoAberto - linhaDesde;
            foreach (ItemLinha l in itensLinha)
            {
                if (desde >= l.Atraso)
                {
                    l.Entrada.Alvo = 1;
                }
                AvancarMola(l.Entrada, dt);
                AvancarMola(l.Escala, dt);
                double e = l.Entrada.Valor;
                // sai da barra e vai para o seu lugar
                double origemY = posicaoBarra.Y + 26 * s;
                double y = origemY + (l.CentroFinal.Y - origemY) * e;
                double x = centro.X + (l.CentroFinal.X - centro.X) * e;
                Colocar(l.Visual, x - l.Diametro / 2, y - l.Diametro / 2);
                double k = (0.4 + 0.6 * Math.Max(0, e)) * l.Escala.Valor;
                l.Escalar.ScaleX = k;
                l.Escalar.ScaleY = k;
                l.Visual.Opacity = Util.Limitar(e * 1.5, 0, 1);
            }
        }




        //Linha de ferramentas / mais apps
        //------------------------------------------------------------------

        private void AbrirLinha(int tipo, bool fixa)
        {
            if (tipoLinha == tipo)
            {
                linhaFixa = linhaFixa || fixa;
                return;
            }
            FecharLinha();
            List<ItemLinha> lista = tipo == LinhaFerramentas ? CriarFerramentas() : CriarItensMais();
            if (lista.Count == 0)
            {
                return;
            }
            tipoLinha = tipo;
            linhaFixa = fixa;
            linhaDesde = tempoAberto;

            double d = 50 * s;
            double espaco = 10 * s;
            int porLinha = Math.Max(1, (int)((larguraDip - 32 + espaco) / (d + espaco)));
            porLinha = Math.Min(porLinha, 14);
            porLinha = Math.Min(porLinha, lista.Count);
            int linhas = (int)Math.Ceiling(lista.Count / (double)porLinha);
            double topo = posicaoBarra.Y + 52 * s + 16 * s;
            double alturaTotal = linhas * d + (linhas - 1) * espaco;
            if (topo + alturaTotal > alturaDip - 10)
            {
                topo = Math.Max(10, alturaDip - 10 - alturaTotal);
            }

            for (int i = 0; i < lista.Count; i++)
            {
                ItemLinha it = lista[i];
                int linha = i / porLinha;
                int coluna = i % porLinha;
                int nestaLinha = Math.Min(porLinha, lista.Count - linha * porLinha);
                double larguraLinha = nestaLinha * d + (nestaLinha - 1) * espaco;
                double x = centro.X - larguraLinha / 2 + coluna * (d + espaco) + d / 2;
                double y = topo + linha * (d + espaco) + d / 2;
                it.CentroFinal = new Point(x, y);
                it.Diametro = d;
                it.Atraso = coluna * 0.008 + linha * 0.02;
                it.Entrada.Saltar(0);
                it.Escala.Saltar(1);

                PainelVidro v = NovoPainel(d / 2);
                v.Width = d;
                v.Height = d;
                v.Margem = 14;
                v.LarguraCurva = d * 0.35;
                v.AplicarAparencia();
                v.IsHitTestVisible = false;
                if (it.Icone != null)
                {
                    Image img = new Image();
                    img.Source = it.Icone;
                    img.Width = 28 * s;
                    img.Height = 28 * s;
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    v.Children.Add(img);
                }
                else
                {
                    TextBlock g = Glifo(it.Glifo ?? Tema.IconeApp, 18 * s);
                    v.Children.Add(g);
                }
                it.Escalar = new ScaleTransform(0.4, 0.4);
                v.RenderTransformOrigin = new Point(0.5, 0.5);
                v.RenderTransform = it.Escalar;
                v.Opacity = 0;
                it.Visual = v;
                Colocar(v, centro.X - d / 2, posicaoBarra.Y);
                camadaBarra.Children.Add(v);
                itensLinha.Add(it);
            }
        }

        private void FecharLinha()
        {
            foreach (ItemLinha l in itensLinha)
            {
                if (camadaBarra != null)
                {
                    camadaBarra.Children.Remove(l.Visual);
                }
                RemoverPainel(l.Visual);
            }
            itensLinha.Clear();
            tipoLinha = LinhaNenhuma;
            linhaFixa = false;
        }

        private ItemLinha Item(string nome, string glifo, Action acao)
        {
            ItemLinha i = new ItemLinha();
            i.Nome = nome;
            i.Glifo = glifo;
            i.Acao = acao;
            return i;
        }

        private List<ItemLinha> CriarFerramentas()
        {
            List<ItemLinha> lista = new List<ItemLinha>();
            lista.Add(Item("Calculadora", Tema.IconeCalculadora, () => FazerEFechar(() => Acoes.Abrir("calc.exe"))));
            lista.Add(Item("Relógio e temporizador", Tema.IconeTemporizador, () => FazerEFechar(() => Acoes.Abrir("ms-clock:"))));
            lista.Add(Item("Histórico da área de transferência", Tema.IconeColar, () => FecharEDepois(() => Win32.PremirWinMais(Win32.VK_V), 120)));
            lista.Add(Item("Captura de ecrã", Tema.IconeCamara, () => FecharEDepois(() => Acoes.Abrir("ms-screenclip:"), 150)));
            lista.Add(Item("Conta-gotas (copiar cor)", Tema.IconeContaGotas, () => EntrarContaGotas()));
            lista.Add(Item("Lupa", Tema.IconeLupa, () => FazerEFechar(() => Acoes.Abrir("magnify.exe"))));

            bool? micDesligado = Audio.MicrofoneDesligado();
            if (micDesligado != null)
            {
                bool desligado = micDesligado.Value;
                lista.Add(Item(desligado ? "Ligar o microfone" : "Desligar o microfone",
                    desligado ? Tema.IconeMicrofoneDesligado : Tema.IconeMicrofone,
                    () =>
                    {
                        bool? agora = Audio.TrocarMicrofone();
                        if (agora == null)
                        {
                            MostrarAviso("Não foi possível mudar o microfone", () => Fechar(false, true));
                        }
                        else
                        {
                            MostrarAviso(agora.Value ? "Microfone desligado" : "Microfone ligado", () => Fechar(false, true));
                        }
                    }));
            }

            lista.Add(Item("Emojis", Tema.IconeEmoji, () => FecharEDepois(() => Win32.PremirWinMais(Win32.VK_OEM_PERIOD), 120)));
            lista.Add(Item("Gestor de Tarefas", Tema.IconeGestor, () => FazerEFechar(() => Acoes.Abrir("taskmgr.exe"))));
            lista.Add(Item("Terminal", Tema.IconeTerminal, () => FazerEFechar(() => AbrirTerminal())));
            lista.Add(Item("Explorador de Ficheiros", Tema.IconePasta, () => FazerEFechar(() => Acoes.Abrir("explorer.exe"))));
            lista.Add(Item("Definições do Windows", Tema.IconeDefinicoes, () => FazerEFechar(() => Acoes.Abrir("ms-settings:"))));
            lista.Add(Item("Bloquear o PC", Tema.IconeBloquear, () =>
            {
                Esconder(false);
                Win32.LockWorkStation();
            }));
            return lista;
        }

        private static void AbrirTerminal()
        {
            string wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
            if (File.Exists(wt) == true)
            {
                Acoes.Abrir(wt);
            }
            else
            {
                Acoes.Abrir("powershell.exe");
            }
        }

        private List<ItemLinha> CriarItensMais()
        {
            List<ItemLinha> lista = new List<ItemLinha>();
            foreach (GrupoApp g in gruposExtra)
            {
                GrupoApp grupo = g;
                ItemLinha i = new ItemLinha();
                i.Nome = grupo.Janelas.Count > 1 ? grupo.Nome + "  ·  " + grupo.Janelas.Count + " janelas" : grupo.Nome;
                i.Icone = grupo.Icone;
                i.Glifo = Tema.IconeApp;
                i.Acao = () =>
                {
                    if (grupo.Aberta == true)
                    {
                        FecharEAtivar(grupo.Janelas[0].Hwnd);
                    }
                    else
                    {
                        FazerEFechar(() => Acoes.Lancar(grupo));
                    }
                };
                lista.Add(i);
            }
            return lista;
        }
    }
}
