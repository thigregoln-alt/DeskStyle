using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Aro.Animacao;
using Aro.Vidro;

namespace Aro.Interface
{
    // Uma app (ou outra coisa) no anel
    public class ItemAnel
    {
        public string Nome;
        public string Subtitulo;
        public ImageSource Icone;
        public string Glifo;
        public bool Aberta = true;
        public int NumeroJanelas;
        public object Dados;        // o GrupoApp (ou outra coisa) a que este item corresponde
    }

    // O anel de vidro: o vidro liquido, os icones, a bolha de selecao e o texto do centro.
    // E usado na janela do anel e na pre-visualizacao da janela de personalizacao.
    //
    // Como funciona a bolha "liquida":
    //  - A bolha anda pelo anel com uma mola (anguloBolha).
    //  - A cada frame passamos ao shader onde esta a bolha e quanto o anel deve engordar
    //    para esse lado. O shader junta as duas formas como se fossem gotas de agua.
    public class AnelVisual : Canvas
    {
        public List<ItemAnel> Itens = new List<ItemAnel>();
        public Point Centro;
        public double Fator = 1;
        public double R = 200;          // raio de fora
        public double r = 122;          // raio do buraco
        public PainelVidro Vidro;
        public int Selecionado = -1;

        // animacao de entrada (escala do anel todo) e opacidade.
        // Molas rapidas: o anel responde logo (sem "atraso"), mas ainda com um bocadinho de mola.
        public Mola Entrada = new Mola(1, 700, 40);
        public Mola Opacidade = new Mola(1, 1400, 75);

        private double passo = 60;
        private ScaleTransform escalaGeral;
        private List<Grid> icones = new List<Grid>();
        private List<Grid> conteudosIcones = new List<Grid>();
        private List<ScaleTransform> escalasIcones = new List<ScaleTransform>();
        private List<Mola> molasIcones = new List<Mola>();
        private List<Mola> entradasIcones = new List<Mola>();
        private List<double> atrasos = new List<double>();
        private TextBlock textoNome;
        private TextBlock textoSub;
        private StackPanel pontos;
        private Ellipse bolhaSimples;
        private Mola anguloBolha = new Mola(-90, 900, 52);
        private Mola presencaBolha = new Mola(0, 900, 55);
        private double forcaBolha = 1;
        private double tempo = 0;




        //Construir
        //------------------------------------------------------------------

        public void Construir(List<ItemAnel> itens, Point centro, double fator)
        {
            Children.Clear();
            icones.Clear();
            conteudosIcones.Clear();
            escalasIcones.Clear();
            molasIcones.Clear();
            entradasIcones.Clear();
            atrasos.Clear();
            this.IsHitTestVisible = false;

            Itens = itens;
            Centro = centro;
            Fator = fator;
            R = 200 * fator;
            r = 122 * fator;
            double largura = R - r;
            double meio = (R + r) / 2;
            int n = Math.Max(1, itens.Count);
            passo = 360.0 / n;
            Selecionado = -1;
            tempo = 0;

            escalaGeral = new ScaleTransform(1, 1, centro.X, centro.Y);
            this.RenderTransform = escalaGeral;

            // sombra suave no buraco (o texto branco le-se melhor em fundos claros)
            Ellipse vinheta = new Ellipse();
            vinheta.Width = 2 * r;
            vinheta.Height = 2 * r;
            RadialGradientBrush gradiente = new RadialGradientBrush();
            gradiente.GradientStops.Add(new GradientStop(Color.FromArgb(70, 0, 0, 0), 0));
            gradiente.GradientStops.Add(new GradientStop(Color.FromArgb(40, 0, 0, 0), 0.6));
            gradiente.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            gradiente.Freeze();
            vinheta.Fill = gradiente;
            Colocar(vinheta, centro.X - r, centro.Y - r);
            Children.Add(vinheta);

            // o vidro do anel
            Vidro = new PainelVidro();
            Vidro.EhAnel = true;
            Vidro.Forma = PainelVidro.FormaAnel;
            Vidro.RaioInterior = r;
            Vidro.Width = 2 * R;
            Vidro.Height = 2 * R;
            Vidro.Margem = 30;
            Vidro.LarguraCurva = largura * 0.5;
            Vidro.FatorSombra = 0.9;
            Vidro.AplicarAparencia();
            Vidro.IsHitTestVisible = false;
            Colocar(Vidro, centro.X - R, centro.Y - R);
            Children.Add(Vidro);

            // sem o shader completo, a bolha e um circulo de vidro simples por cima
            if (EfeitoVidro.Completo == false)
            {
                bolhaSimples = new Ellipse();
                bolhaSimples.Stroke = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));
                bolhaSimples.StrokeThickness = 1.5;
                bolhaSimples.Fill = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
                Children.Add(bolhaSimples);
            }
            else
            {
                bolhaSimples = null;
            }

            // icones
            for (int i = 0; i < itens.Count; i++)
            {
                ItemAnel item = itens[i];
                double a = (-90 + i * passo) * Math.PI / 180;
                Point p = new Point(centro.X + Math.Cos(a) * meio, centro.Y + Math.Sin(a) * meio);
                Grid g = CriarIcone(item);
                ScaleTransform e = new ScaleTransform(0, 0);
                g.RenderTransformOrigin = new Point(0.5, 0.5);
                g.RenderTransform = e;
                g.Opacity = 0;
                Colocar(g, p.X - g.Width / 2, p.Y - g.Height / 2);
                Children.Add(g);
                icones.Add(g);
                escalasIcones.Add(e);
                molasIcones.Add(new Mola(1, 900, 48));
                entradasIcones.Add(new Mola(0, 800, 44));
                atrasos.Add(Math.Min(0.08, i * 0.008));
            }

            // texto do centro
            Grid caixaCentro = new Grid();
            caixaCentro.Width = 2 * r;
            caixaCentro.Height = 2 * r;
            StackPanel textos = new StackPanel();
            textos.VerticalAlignment = VerticalAlignment.Center;
            textos.HorizontalAlignment = HorizontalAlignment.Center;
            textoNome = new TextBlock();
            textoNome.FontFamily = Tema.FonteTitulo;
            textoNome.FontSize = 21 * fator;
            textoNome.FontWeight = FontWeights.SemiBold;
            textoNome.Foreground = Tema.PincelTexto;
            textoNome.TextAlignment = TextAlignment.Center;
            textoNome.HorizontalAlignment = HorizontalAlignment.Center;
            textoNome.TextTrimming = TextTrimming.CharacterEllipsis;
            textoNome.MaxWidth = r * 1.6;
            textoSub = new TextBlock();
            textoSub.FontFamily = Tema.FonteTexto;
            textoSub.FontSize = 12.5 * fator;
            textoSub.Foreground = Tema.PincelTextoSuave;
            textoSub.TextAlignment = TextAlignment.Center;
            textoSub.HorizontalAlignment = HorizontalAlignment.Center;
            textoSub.TextTrimming = TextTrimming.CharacterEllipsis;
            textoSub.MaxWidth = r * 1.45;
            textoSub.Margin = new Thickness(0, 3 * fator, 0, 0);
            pontos = new StackPanel();
            pontos.Orientation = Orientation.Horizontal;
            pontos.HorizontalAlignment = HorizontalAlignment.Center;
            pontos.Margin = new Thickness(0, 12 * fator, 0, 0);
            textos.Children.Add(textoNome);
            textos.Children.Add(textoSub);
            textos.Children.Add(pontos);
            textos.Effect = Tema.SombraTexto();
            caixaCentro.Children.Add(textos);
            Colocar(caixaCentro, centro.X - r, centro.Y - r);
            Children.Add(caixaCentro);

            anguloBolha.Saltar(-90);
            presencaBolha.Saltar(0);
            AtualizarCentro();
        }

        private Grid CriarIcone(ItemAnel item)
        {
            double t = 52 * Fator;
            Grid g = new Grid();
            g.Width = t;
            g.Height = t;
            g.IsHitTestVisible = false;
            Grid conteudo = new Grid();
            PorIcone(conteudo, item.Icone, item.Glifo);
            g.Children.Add(conteudo);
            conteudosIcones.Add(conteudo);
            // numero de janelas (so se for mais do que uma)
            if (item.NumeroJanelas > 1)
            {
                Border emblema = new Border();
                emblema.MinWidth = 17 * Fator;
                emblema.Height = 17 * Fator;
                emblema.CornerRadius = new CornerRadius(8.5 * Fator);
                emblema.Background = new SolidColorBrush(Color.FromArgb(200, 20, 22, 30));
                emblema.BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
                emblema.BorderThickness = new Thickness(1);
                emblema.HorizontalAlignment = HorizontalAlignment.Right;
                emblema.VerticalAlignment = VerticalAlignment.Bottom;
                emblema.Margin = new Thickness(0, 0, -2 * Fator, -1 * Fator);
                TextBlock numero = new TextBlock();
                numero.Text = item.NumeroJanelas.ToString();
                numero.FontFamily = Tema.FonteTexto;
                numero.FontSize = 10 * Fator;
                numero.FontWeight = FontWeights.SemiBold;
                numero.Foreground = Tema.PincelTexto;
                numero.HorizontalAlignment = HorizontalAlignment.Center;
                numero.VerticalAlignment = VerticalAlignment.Center;
                numero.Margin = new Thickness(4 * Fator, 0, 4 * Fator, 0);
                emblema.Child = numero;
                g.Children.Add(emblema);
            }
            return g;
        }




        // Imagem da app (ou um simbolo, se ainda nao houver imagem)
        private void PorIcone(Grid conteudo, ImageSource icone, string glifo)
        {
            conteudo.Children.Clear();
            if (icone != null)
            {
                Image img = new Image();
                img.Source = icone;
                img.Width = 40 * Fator;
                img.Height = 40 * Fator;
                img.Stretch = Stretch.Uniform;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                conteudo.Children.Add(img);
            }
            else
            {
                TextBlock t = new TextBlock();
                t.Text = glifo ?? Tema.IconeApp;
                t.FontFamily = Tema.FonteIcones;
                t.FontSize = 24 * Fator;
                t.Foreground = Tema.PincelTexto;
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.VerticalAlignment = VerticalAlignment.Center;
                conteudo.Children.Add(t);
            }
        }

        // O icone de uma app chegou depois de o anel abrir: troca o simbolo pela imagem
        public void TrocarIcone(int i, ImageSource icone)
        {
            if (i < 0 || i >= conteudosIcones.Count || icone == null)
            {
                return;
            }
            PorIcone(conteudosIcones[i], icone, null);
        }




        //Selecao
        //------------------------------------------------------------------

        public void Selecionar(int i, bool saltar = false)
        {
            if (i >= Itens.Count)
            {
                i = -1;
            }
            if (i == Selecionado)
            {
                return;
            }
            Selecionado = i;
            if (i < 0)
            {
                presencaBolha.Alvo = 0;
            }
            else
            {
                double alvo = -90 + i * passo;
                if (saltar == true || presencaBolha.Valor < 0.05)
                {
                    anguloBolha.Saltar(alvo);
                }
                else
                {
                    anguloBolha.Alvo = AnguloMaisPerto(anguloBolha.Valor, alvo);
                }
                presencaBolha.Alvo = forcaBolha;
            }
            for (int k = 0; k < molasIcones.Count; k++)
            {
                molasIcones[k].Alvo = k == i ? 1.18 : 1.0;
            }
            AtualizarCentro();
        }

        // Bolha mais fraca quando o que esta escolhido e outra coisa (um cartao, um botao)
        public void DestacarSelecao(bool forte)
        {
            forcaBolha = forte ? 1.0 : 0.75;
            if (Selecionado >= 0)
            {
                presencaBolha.Alvo = forcaBolha;
            }
        }

        public ItemAnel ItemSelecionado
        {
            get { return Selecionado >= 0 && Selecionado < Itens.Count ? Itens[Selecionado] : null; }
        }

        // Muda o subtitulo do centro (ex.: titulo do cartao debaixo do rato)
        public void DefinirSubtitulo(string texto)
        {
            if (textoSub != null)
            {
                textoSub.Text = texto ?? "";
            }
        }

        public void AtualizarCentro()
        {
            if (textoNome == null)
            {
                return;
            }
            ItemAnel item = ItemSelecionado;
            textoNome.Text = item != null ? item.Nome : "";
            textoSub.Text = item != null ? (item.Subtitulo ?? "") : "";

            // pontinhos: um por item (o escolhido e mais comprido)
            pontos.Children.Clear();
            int n = Itens.Count;
            if (n <= 1)
            {
                return;
            }
            if (n > 14)
            {
                TextBlock posicao = new TextBlock();
                posicao.Text = (Selecionado + 1) + " / " + n;
                posicao.FontFamily = Tema.FonteTexto;
                posicao.FontSize = 11 * Fator;
                posicao.Foreground = Tema.PincelTextoSuave;
                pontos.Children.Add(posicao);
                return;
            }
            for (int i = 0; i < n; i++)
            {
                Border ponto = new Border();
                bool ativo = i == Selecionado;
                ponto.Width = (ativo ? 15 : 5) * Fator;
                ponto.Height = 5 * Fator;
                ponto.CornerRadius = new CornerRadius(2.5 * Fator);
                ponto.Margin = new Thickness(2.5 * Fator, 0, 2.5 * Fator, 0);
                ponto.Background = ativo ? Tema.PincelTexto : Tema.PincelSeparador;
                if (ativo == false)
                {
                    ponto.Background = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));
                }
                pontos.Children.Add(ponto);
            }
        }




        //Onde esta o rato
        //------------------------------------------------------------------

        // Item debaixo de um ponto (coordenadas do Canvas pai). -1 = nenhum.
        // Conta toda a faixa do anel, nao so o icone.
        public int ItemNoPonto(Point p)
        {
            if (Itens.Count == 0)
            {
                return -1;
            }
            Vector v = p - Centro;
            double distancia = v.Length;
            if (distancia < r - 4 * Fator || distancia > R + 12 * Fator)
            {
                return -1;
            }
            double graus = Math.Atan2(v.Y, v.X) * 180 / Math.PI;
            int i = (int)Math.Round((graus + 90) / passo);
            i = ((i % Itens.Count) + Itens.Count) % Itens.Count;
            return i;
        }

        public bool NoBuraco(Point p)
        {
            return (p - Centro).Length < r - 4 * Fator;
        }

        public bool DentroDoAnel(Point p)
        {
            return (p - Centro).Length <= R + 12 * Fator;
        }




        //Animacao (um passo por frame)
        //------------------------------------------------------------------

        public void Passo(double dt)
        {
            Definicoes d = Definicoes.Atual;
            bool animar = d.Animacoes;
            dt *= d.VelocidadeAnimacao;
            tempo += dt;

            Avancar(Entrada, dt, animar);
            Avancar(Opacidade, dt, animar);
            if (escalaGeral != null)
            {
                escalaGeral.ScaleX = Entrada.Valor;
                escalaGeral.ScaleY = Entrada.Valor;
            }
            this.Opacity = Util.Limitar(Opacidade.Valor, 0, 1);

            for (int i = 0; i < icones.Count; i++)
            {
                if (tempo >= atrasos[i])
                {
                    entradasIcones[i].Alvo = 1;
                }
                Avancar(entradasIcones[i], dt, animar);
                Avancar(molasIcones[i], dt, animar);
                double e = Math.Max(0, entradasIcones[i].Valor) * molasIcones[i].Valor;
                escalasIcones[i].ScaleX = e;
                escalasIcones[i].ScaleY = e;
                double transparencia = Itens[i].Aberta ? 1.0 : 0.62;
                icones[i].Opacity = Util.Limitar(entradasIcones[i].Valor * 1.3, 0, 1) * transparencia;
            }

            // bolha liquida
            Avancar(anguloBolha, dt, animar);
            Avancar(presencaBolha, dt, animar);
            double presenca = Util.Limitar(presencaBolha.Valor, 0, 1.2);
            double a = anguloBolha.Valor * Math.PI / 180;
            double meio = (R + r) / 2;
            double largura = R - r;
            double flex = d.Flexibilidade;
            double velocidade = Math.Abs(anguloBolha.Velocidade);
            double extra = Math.Min(velocidade / 1800.0, 0.5);
            double raioBolha = largura * 0.50 * presenca;
            double bx = Math.Cos(a) * meio * 1.02;
            double by = Math.Sin(a) * meio * 1.02;
            double engorda = largura * 0.10 * flex * presenca * (1 + extra);
            double suavidade = Math.Max(1, largura * 0.40 * flex);
            if (Vidro != null)
            {
                Vidro.DefinirLiquido(bx, by, raioBolha < 1 ? 0 : raioBolha, engorda * Math.Cos(a), engorda * Math.Sin(a), suavidade);
            }
            if (bolhaSimples != null)
            {
                double diametro = Math.Max(0, raioBolha * 2);
                bolhaSimples.Width = diametro;
                bolhaSimples.Height = diametro;
                Colocar(bolhaSimples, Centro.X + bx - diametro / 2, Centro.Y + by - diametro / 2);
                bolhaSimples.Opacity = Util.Limitar(presenca, 0, 1);
            }
        }

        private static void Avancar(Mola m, double dt, bool animar)
        {
            if (animar == false)
            {
                m.Saltar(m.Alvo);
                return;
            }
            m.Passo(dt);
        }




        //Vidro
        //------------------------------------------------------------------

        public void DefinirFundo(ImageSource nitida, ImageSource desfocada, double largura, double altura)
        {
            if (Vidro != null)
            {
                Vidro.DefinirFundo(nitida, desfocada, largura, altura);
            }
        }

        public void AlinharFundo(Visual raiz)
        {
            if (Vidro != null)
            {
                Vidro.AlinharFundo(raiz);
            }
        }

        public void LimparFundo()
        {
            if (Vidro != null)
            {
                Vidro.LimparFundo();
            }
        }




        //Utilidades
        //------------------------------------------------------------------

        private static void Colocar(UIElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
        }

        public static double AnguloMaisPerto(double atual, double alvo)
        {
            double d = alvo - atual;
            while (d > 180)
            {
                d -= 360;
            }
            while (d < -180)
            {
                d += 360;
            }
            return atual + d;
        }
    }
}
