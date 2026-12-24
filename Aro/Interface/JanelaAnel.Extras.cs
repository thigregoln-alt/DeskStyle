using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Aro.Animacao;
using Aro.Janelas;
using Aro.Vidro;

namespace Aro.Interface
{
    // Menu do botao direito, conta-gotas e avisos ("Copiado!").
    public partial class JanelaAnel
    {
        // menu
        private bool menuAberto = false;
        private PainelVidro menu;
        private ScaleTransform escalaMenu;
        private Mola entradaMenu = new Mola(0, 420, 30);

        // conta-gotas
        private const int PixeisLupa = 15;
        private PainelVidro lupa;
        private WriteableBitmap bitmapLupa;
        private byte[] memoriaLupa = new byte[PixeisLupa * PixeisLupa * 4];
        private PainelVidro pilulaCor;
        private TextBlock textoCor;
        private Border amostraCor;
        private Color corAtual;

        // aviso
        private PainelVidro aviso;
        private ScaleTransform escalaAviso;
        private Mola entradaAviso = new Mola(0, 360, 26);
        private DispatcherTimer temporizadorAviso;




        //Menu do botao direito
        //------------------------------------------------------------------

        private void AbrirMenu(object alvo)
        {
            FecharMenu();
            List<Tuple<string, string, Action>> opcoes = new List<Tuple<string, string, Action>>();

            ItemAnel item = alvo as ItemAnel;
            CartaoPrevisao c = alvo as CartaoPrevisao;
            GrupoApp g = null;
            if (item != null)
            {
                g = item.Dados as GrupoApp;
            }
            else if (c != null)
            {
                g = c.Grupo;
                if (c.NovaJanela == false)
                {
                    CartaoPrevisao cartao = c;
                    opcoes.Add(Tuple.Create(Tema.IconeFechar, "Fechar esta janela", new Action(() => FecharJanelaDoCartao(cartao))));
                }
            }
            if (g == null)
            {
                return;
            }

            GrupoApp grupo = g;
            if (Definicoes.Atual.EstaFixada(grupo.Chave) == true)
            {
                opcoes.Add(Tuple.Create(Tema.IconeDesafixar, "Desafixar do anel", new Action(() =>
                {
                    Definicoes.Atual.Desafixar(grupo.Chave);
                    ReconstruirAnel();
                })));
            }
            else
            {
                opcoes.Add(Tuple.Create(Tema.IconeFixar, "Fixar no anel", new Action(() =>
                {
                    AppFixada af = new AppFixada();
                    af.Chave = grupo.Chave;
                    af.Nome = grupo.Nome;
                    af.Caminho = grupo.Caminho;
                    af.Aumid = grupo.Aumid;
                    Definicoes.Atual.Fixar(af);
                    ReconstruirAnel();
                })));
            }
            if (PodeAbrirNova(grupo) == true)
            {
                opcoes.Add(Tuple.Create(Tema.IconeAdicionar, "Nova janela", new Action(() => FazerEFechar(() => Acoes.Lancar(grupo)))));
            }
            if (item != null && grupo.Aberta == true)
            {
                int n = grupo.Janelas.Count;
                opcoes.Add(Tuple.Create(Tema.IconeFechar, n > 1 ? "Fechar as " + n + " janelas" : "Fechar a janela", new Action(() =>
                {
                    foreach (JanelaAberta j in grupo.Janelas)
                    {
                        Acoes.FecharJanela(j.Hwnd);
                    }
                    ReconstruirDepois(450);
                })));
            }

            menu = NovoPainel(16 * s);
            menu.Margem = 18;
            menu.FatorSombra = 1.2;
            menu.AplicarAparencia();
            StackPanel lista = new StackPanel();
            lista.Margin = new Thickness(6 * s);
            foreach (Tuple<string, string, Action> o in opcoes)
            {
                lista.Children.Add(LinhaMenu(o.Item1, o.Item2, o.Item3));
            }
            menu.Children.Add(lista);
            menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size tamanho = menu.DesiredSize;
            double x = Util.Limitar(rato.X + 6, 8, Math.Max(8, larguraDip - tamanho.Width - 8));
            double y = Util.Limitar(rato.Y + 6, 8, Math.Max(8, alturaDip - tamanho.Height - 8));
            Colocar(menu, x, y);
            escalaMenu = new ScaleTransform(0.9, 0.9);
            menu.RenderTransformOrigin = new Point(0, 0);
            menu.RenderTransform = escalaMenu;
            menu.Opacity = 0;
            raiz.Children.Add(menu);
            entradaMenu.Saltar(0);
            entradaMenu.Alvo = 1;
            menuAberto = true;
        }

        private Border LinhaMenu(string glifo, string texto, Action acao)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(10 * s);
            b.Padding = new Thickness(12 * s, 8 * s, 18 * s, 8 * s);
            b.Background = Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            TextBlock g = Glifo(glifo, 13 * s);
            g.Margin = new Thickness(0, 0, 12 * s, 0);
            sp.Children.Add(g);
            sp.Children.Add(Texto(texto, 13 * s));
            b.Child = sp;
            b.MouseEnter += (o, e) => b.Background = Tema.PincelRealce;
            b.MouseLeave += (o, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (o, e) =>
            {
                e.Handled = true;
                FecharMenu();
                acao();
            };
            return b;
        }

        private void FecharMenu()
        {
            if (menu != null)
            {
                raiz.Children.Remove(menu);
                RemoverPainel(menu);
                menu = null;
            }
            menuAberto = false;
        }




        //Conta-gotas: aponta para qualquer pixel do ecra e copia a cor
        //------------------------------------------------------------------

        private void EntrarContaGotas()
        {
            modo = ModoContaGotas;
            atalho.Segurando = false;
            EsconderAnelEBarra();

            double d = 132 * s;
            lupa = NovoPainel(d / 2);
            lupa.FundoNitido = true;
            lupa.DefinirFundo(captura.Nitida, captura.Desfocada, larguraDip, alturaDip);
            lupa.Width = d;
            lupa.Height = d;
            lupa.Margem = 18;
            lupa.FatorBrilho = 1.3;
            lupa.AplicarAparencia();
            lupa.IsHitTestVisible = false;

            bitmapLupa = new WriteableBitmap(PixeisLupa, PixeisLupa, 96, 96, PixelFormats.Bgr32, null);
            double dentro = d - 14 * s;
            Image img = new Image();
            img.Source = bitmapLupa;
            img.Width = dentro;
            img.Height = dentro;
            img.Stretch = Stretch.Fill;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            img.Clip = new EllipseGeometry(new Point(dentro / 2, dentro / 2), dentro / 2, dentro / 2);
            lupa.Children.Add(img);
            // quadradinho do pixel do meio
            Border mira = new Border();
            mira.Width = dentro / PixeisLupa + 2;
            mira.Height = dentro / PixeisLupa + 2;
            mira.BorderBrush = Brushes.White;
            mira.BorderThickness = new Thickness(1.5);
            mira.HorizontalAlignment = HorizontalAlignment.Center;
            mira.VerticalAlignment = VerticalAlignment.Center;
            lupa.Children.Add(mira);
            raiz.Children.Add(lupa);

            pilulaCor = NovoPainel(15 * s);
            pilulaCor.Height = 30 * s;
            pilulaCor.Margem = 12;
            pilulaCor.AplicarAparencia();
            pilulaCor.IsHitTestVisible = false;
            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            sp.Margin = new Thickness(8 * s, 0, 14 * s, 0);
            sp.VerticalAlignment = VerticalAlignment.Center;
            amostraCor = new Border();
            amostraCor.Width = 16 * s;
            amostraCor.Height = 16 * s;
            amostraCor.CornerRadius = new CornerRadius(8 * s);
            amostraCor.BorderBrush = Tema.PincelSeparador;
            amostraCor.BorderThickness = new Thickness(1);
            amostraCor.Margin = new Thickness(0, 0, 8 * s, 0);
            sp.Children.Add(amostraCor);
            textoCor = Texto("#000000", 12.5 * s, false, true);
            textoCor.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            textoCor.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(textoCor);
            pilulaCor.Children.Add(sp);
            raiz.Children.Add(pilulaCor);

            this.Cursor = Cursors.Cross;
            AtualizarLupa();
        }

        private void AtualizarLupa()
        {
            if (lupa == null || captura == null)
            {
                return;
            }
            int px = (int)Math.Floor(rato.X * escala);
            int py = (int)Math.Floor(rato.Y * escala);
            int metade = PixeisLupa / 2;
            for (int y = 0; y < PixeisLupa; y++)
            {
                for (int x = 0; x < PixeisLupa; x++)
                {
                    Color c = captura.CorEm(px - metade + x, py - metade + y);
                    int i = (y * PixeisLupa + x) * 4;
                    memoriaLupa[i] = c.B;
                    memoriaLupa[i + 1] = c.G;
                    memoriaLupa[i + 2] = c.R;
                    memoriaLupa[i + 3] = 255;
                }
            }
            bitmapLupa.WritePixels(new Int32Rect(0, 0, PixeisLupa, PixeisLupa), memoriaLupa, PixeisLupa * 4, 0);
            corAtual = captura.CorEm(px, py);
            textoCor.Text = Hex(corAtual);
            amostraCor.Background = new SolidColorBrush(corAtual);

            // a lupa fica ao lado do rato (e muda de lado perto das bordas)
            double d = lupa.Width;
            double lx = rato.X + 24 * s;
            double ly = rato.Y + 24 * s;
            if (lx + d > larguraDip - 8)
            {
                lx = rato.X - 24 * s - d;
            }
            if (ly + d + 40 * s > alturaDip - 8)
            {
                ly = rato.Y - 24 * s - d - 40 * s;
            }
            Colocar(lupa, lx, ly);
            Colocar(pilulaCor, lx + d / 2 - pilulaCor.ActualWidth / 2, ly + d + 8 * s);
        }

        private static string Hex(Color c)
        {
            return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        private void EscolherCor()
        {
            string hex = Hex(corAtual);
            CopiarTexto(hex);
            MostrarAviso("Cor " + hex + " copiada", () => Fechar(false, true));
        }

        private void FecharContaGotasUi()
        {
            if (lupa != null)
            {
                raiz.Children.Remove(lupa);
                RemoverPainel(lupa);
                lupa = null;
            }
            if (pilulaCor != null)
            {
                raiz.Children.Remove(pilulaCor);
                RemoverPainel(pilulaCor);
                pilulaCor = null;
            }
            this.Cursor = null;
        }




        //Avisos ("Copiado!", "Microfone desligado"...)
        //------------------------------------------------------------------

        private void MostrarAviso(string texto, Action depois)
        {
            modo = ModoAviso;
            atalho.Segurando = false;
            FecharContaGotasUi();
            FecharPesquisaUi();
            EsconderAnelEBarra();
            if (aviso != null)
            {
                raiz.Children.Remove(aviso);
                RemoverPainel(aviso);
            }

            aviso = NovoPainel(21 * s);
            aviso.Height = 42 * s;
            aviso.Margem = 18;
            aviso.AplicarAparencia();
            aviso.IsHitTestVisible = false;
            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.Margin = new Thickness(16 * s, 0, 20 * s, 0);
            TextBlock visto = Glifo(Tema.IconeVisto, 14 * s);
            visto.Margin = new Thickness(0, 0, 10 * s, 0);
            sp.Children.Add(visto);
            sp.Children.Add(Texto(texto, 13.5 * s, false, true));
            aviso.Children.Add(sp);
            aviso.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Colocar(aviso, centro.X - aviso.DesiredSize.Width / 2, centro.Y - 21 * s);
            escalaAviso = new ScaleTransform(0.85, 0.85);
            aviso.RenderTransformOrigin = new Point(0.5, 0.5);
            aviso.RenderTransform = escalaAviso;
            aviso.Opacity = 0;
            raiz.Children.Add(aviso);
            entradaAviso.Saltar(0);
            entradaAviso.Alvo = 1;

            if (temporizadorAviso != null)
            {
                temporizadorAviso.Stop();
            }
            temporizadorAviso = new DispatcherTimer();
            temporizadorAviso.Interval = TimeSpan.FromMilliseconds(950);
            temporizadorAviso.Tick += (o, e) =>
            {
                temporizadorAviso.Stop();
                if (modo == ModoAviso && depois != null)
                {
                    depois();
                }
            };
            temporizadorAviso.Start();
        }

        // Esconde o anel, a barra, os cartoes e a linha (para o conta-gotas e os avisos)
        private void EsconderAnelEBarra()
        {
            FecharPrevisoes();
            FecharLinha();
            FecharMenu();
            if (anel != null)
            {
                anel.Opacidade.Alvo = 0;
                anel.Entrada.Alvo = 0.9;
            }
            entradaBarra.Alvo = 0;
        }

        private void PassoExtras(double dt)
        {
            if (menu != null)
            {
                AvancarMola(entradaMenu, dt);
                double e = entradaMenu.Valor;
                escalaMenu.ScaleX = 0.9 + 0.1 * e;
                escalaMenu.ScaleY = 0.9 + 0.1 * e;
                menu.Opacity = Util.Limitar(e * 1.4, 0, 1);
            }
            if (lupa != null)
            {
                AtualizarLupa();
            }
            if (aviso != null)
            {
                AvancarMola(entradaAviso, dt);
                double e = entradaAviso.Valor;
                escalaAviso.ScaleX = 0.85 + 0.15 * e;
                escalaAviso.ScaleY = 0.85 + 0.15 * e;
                aviso.Opacity = Util.Limitar(e * 1.4, 0, 1);
            }
        }

        private void FecharAvisoUi()
        {
            if (temporizadorAviso != null)
            {
                temporizadorAviso.Stop();
            }
            if (aviso != null)
            {
                raiz.Children.Remove(aviso);
                RemoverPainel(aviso);
                aviso = null;
            }
        }

        private static void CopiarTexto(string texto)
        {
            // a area de transferencia pode estar ocupada por outro programa: tentar algumas vezes
            for (int tentativa = 0; tentativa < 5; tentativa++)
            {
                try
                {
                    Clipboard.SetText(texto);
                    return;
                }
                catch
                {
                    System.Threading.Thread.Sleep(30);
                }
            }
            Registo.Escrever("Nao foi possivel copiar para a area de transferencia.");
        }
    }
}
