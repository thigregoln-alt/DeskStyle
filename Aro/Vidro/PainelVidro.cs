using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace Aro.Vidro
{
    // Um painel com fundo de vidro. Tudo o que se mete dentro (Children) fica por cima do vidro.
    //
    // Como o vidro funciona:
    //  - Quando o anel abre tiramos uma "foto" do ecra (CapturaEcra).
    //  - O fundo deste painel e essa foto (desfocada ou nitida), colocada exatamente
    //    no sitio do ecra que esta por tras do painel. Assim parece transparente.
    //  - Por cima corre o shader EfeitoVidro (refracao, brilho, sombra, tinta).
    //  - Se o shader nao estiver disponivel, usa um vidro simples (recorte + borda clara).
    public class PainelVidro : Grid
    {
        public const int FormaRetangulo = 0;
        public const int FormaAnel = 1;
        public const int FormaBarra = 2;    // barra de tarefas: colada ao fundo do ecra (shader proprio)

        public Rectangle Fundo;
        private ImageBrush pincel;
        private MatrixTransform transformacaoPincel;
        private EfeitoVidro efeito;

        // vidro simples (sem shader)
        private Rectangle tintaSimples;
        private Path bordaSimples;

        private int forma = FormaRetangulo;
        private double raioCantos = 16;
        private double raioInterior = 0;
        private double margem = 16;

        // false = fundo desfocado (vidro fosco); true = fundo nitido (lente limpa)
        public bool FundoNitido = false;

        // Multiplicadores por painel (ex.: a bolha de selecao brilha mais)
        public double FatorBrilho = 1.0;
        public double FatorRefracao = 1.0;
        public double FatorSombra = 1.0;
        public double FatorTinta = 1.0;
        public Color? TintaPropria = null;
        // Largura da zona curva do vidro (DIP). 0 = automatico.
        public double LarguraCurva = 0;
        // true = vidro do anel (mais transparente, sem tinta no tema claro)
        public bool EhAnel = false;

        private double nevoa = 0.05;




        //Constructor
        //------------------------------------------------------------------

        public PainelVidro(bool daBarra = false)
        {
            if (daBarra == true)
            {
                forma = FormaBarra;
                margem = 0;
            }
            this.SnapsToDevicePixels = false;
            transformacaoPincel = new MatrixTransform();
            pincel = new ImageBrush();
            pincel.Stretch = Stretch.Fill;
            pincel.ViewportUnits = BrushMappingMode.Absolute;
            pincel.Viewport = new Rect(0, 0, 100, 100);
            pincel.Transform = transformacaoPincel;
            RenderOptions.SetBitmapScalingMode(pincel, BitmapScalingMode.Linear);

            Fundo = new Rectangle();
            Fundo.Fill = pincel;
            Fundo.IsHitTestVisible = false;
            this.Children.Add(Fundo);

            if (daBarra ? EfeitoVidro.BarraDisponivel : EfeitoVidro.Disponivel)
            {
                efeito = new EfeitoVidro(daBarra);
                Fundo.Effect = efeito;
                Fundo.Margin = new Thickness(-margem);
            }
            else
            {
                tintaSimples = new Rectangle();
                tintaSimples.IsHitTestVisible = false;
                this.Children.Add(tintaSimples);
                bordaSimples = new Path();
                bordaSimples.IsHitTestVisible = false;
                bordaSimples.StrokeThickness = 1.2;
                bordaSimples.Stroke = new LinearGradientBrush(
                    Color.FromArgb(150, 255, 255, 255), Color.FromArgb(40, 255, 255, 255), new Point(0, 0), new Point(1, 1));
                this.Children.Add(bordaSimples);
            }

            Fundo.SizeChanged += AoMudarTamanho;
            this.SizeChanged += AoMudarTamanho;
            AplicarAparencia();
        }




        //Getters / Setters
        //------------------------------------------------------------------

        public int Forma
        {
            get { return forma; }
            set { forma = value; AtualizarForma(); }
        }

        public double RaioCantos
        {
            get { return raioCantos; }
            set { raioCantos = value; AtualizarForma(); }
        }

        public double RaioInterior
        {
            get { return raioInterior; }
            set { raioInterior = value; AtualizarForma(); }
        }

        public double Margem
        {
            get { return margem; }
            set
            {
                margem = value;
                if (efeito != null)
                {
                    // (na barra, a margem e a largura das pontas de baixo e fica dentro do painel)
                    Fundo.Margin = new Thickness(forma == FormaBarra ? 0 : -margem);
                    efeito.Margem = margem;
                }
            }
        }




        // Metodos:
        //------------------------------------------------------------------

        // Imagem de fundo (a foto do ecra) e o tamanho do ecra em DIP
        public void DefinirFundo(ImageSource nitida, ImageSource desfocada, double larguraEcra, double alturaEcra)
        {
            pincel.ImageSource = FundoNitido ? nitida : desfocada;
            pincel.Viewport = new Rect(0, 0, larguraEcra, alturaEcra);
        }

        public void LimparFundo()
        {
            pincel.ImageSource = null;
        }

        // Chamado a cada frame: poe a foto do ecra alinhada com o sitio onde o painel esta agora
        // (o painel pode estar a mexer-se, a crescer ou a rodar por causa das animacoes).
        public void AlinharFundo(Visual raiz)
        {
            if (pincel.ImageSource == null || this.IsVisible == false)
            {
                return;
            }
            try
            {
                GeneralTransform g = Fundo.TransformToAncestor(raiz);
                Matrix m = MatrizDe(g);
                if (m.HasInverse == false)
                {
                    return;
                }
                m.Invert();
                transformacaoPincel.Matrix = m;
            }
            catch (InvalidOperationException)
            {
                // ainda nao esta ligado a janela; tenta no proximo frame
            }
        }

        // Le as definicoes (brilho, refracao, tema...) e aplica ao shader
        public void AplicarAparencia()
        {
            Definicoes d = Definicoes.Atual;
            bool escuro = Tema.Escuro;

            // Tema claro: vidro transparente com nevoa leitosa (como o da Apple).
            // Os paineis com texto levam um pouco de tinta escura para o texto se ler.
            // Tema escuro: vidro fumado.
            Color tinta = Color.FromRgb(14, 16, 24);
            double quantidade;
            if (EhAnel == true)
            {
                quantidade = escuro ? 0.32 : 0.0;
                nevoa = escuro ? 0.0 : 0.05;
            }
            else
            {
                quantidade = escuro ? 0.45 : 0.26;
                nevoa = escuro ? 0.0 : 0.04;
            }
            if (TintaPropria != null)
            {
                tinta = TintaPropria.Value;
                quantidade = TintaPropria.Value.A / 255.0;
            }
            quantidade = Math.Min(1, quantidade * FatorTinta);

            if (efeito != null)
            {
                efeito.Refracao = d.Refracao * FatorRefracao;
                efeito.Borda = LarguraCurva > 0 ? LarguraCurva : 22;
                efeito.Brilho = d.Brilho * FatorBrilho;
                efeito.Tinta = new Point4D(tinta.R / 255.0, tinta.G / 255.0, tinta.B / 255.0, quantidade);
                efeito.Saturacao = 1.2;
                efeito.Dispersao = 0.12;
                efeito.Margem = margem;
                efeito.Sombra = 0.24 * FatorSombra;
                efeito.Lente = 0.10;
                Point4D l = efeito.Liquido;
                efeito.Liquido = new Point4D(l.X, l.Y, l.Z, nevoa);
            }
            else
            {
                double a = Math.Max(quantidade, 0.18);
                tintaSimples.Fill = new SolidColorBrush(Color.FromArgb((byte)(a * 255), tinta.R, tinta.G, tinta.B));
            }
            AtualizarForma();
        }

        // Bolha de selecao e deformacao liquida (so no anel).
        // bx, by, raio: bolha a partir do meio do painel (DIP). ux, uy: quanto o anel engorda. k: suavidade da fusao.
        public void DefinirLiquido(double bx, double by, double raio, double ux, double uy, double k)
        {
            if (efeito == null)
            {
                return;
            }
            efeito.Bolha = new Point4D(bx, by, raio, 0);
            efeito.Liquido = new Point4D(ux, uy, Math.Max(0.01, k), nevoa);
        }

        // So na barra: bolha por baixo do item com o rato (centro e metades, a partir do meio do painel),
        // forca dela (0 a 1), e a luz que segue o rato (forca e posicao)
        public void DefinirBarra(double bx, double by, double meiaLargura, double meiaAltura, double forca, double luz, double ratoX)
        {
            if (efeito == null)
            {
                return;
            }
            efeito.Bolha = new Point4D(bx, by, meiaLargura, meiaAltura);
            efeito.Liquido = new Point4D(forca, luz, ratoX, nevoa);
        }

        // false = esta a ser usado o vidro simples
        public bool TemEfeito
        {
            get { return efeito != null; }
        }

        private void AoMudarTamanho(object sender, SizeChangedEventArgs e)
        {
            AtualizarForma();
        }

        private void AtualizarForma()
        {
            if (efeito != null)
            {
                efeito.Forma = forma;
                efeito.Raio = raioCantos;
                efeito.RaioInterior = raioInterior;
                double largura = Math.Max(1, Fundo.ActualWidth);
                double altura = Math.Max(1, Fundo.ActualHeight);
                efeito.Tamanho = new Point(largura, altura);
                return;
            }

            // vidro simples: recortar o fundo com a forma e desenhar uma borda clara
            double w = this.ActualWidth;
            double h = this.ActualHeight;
            if (w <= 0 || h <= 0)
            {
                return;
            }
            Geometry geometria;
            if (forma == FormaAnel)
            {
                double r = Math.Min(w, h) / 2;
                Point c = new Point(w / 2, h / 2);
                geometria = new CombinedGeometry(GeometryCombineMode.Exclude,
                    new EllipseGeometry(c, r, r), new EllipseGeometry(c, raioInterior, raioInterior));
            }
            else if (forma == FormaBarra)
            {
                // passa para baixo do ecra: so se veem os cantos de cima
                double lado = Math.Max(1, w - margem * 2);
                geometria = new RectangleGeometry(new Rect(margem, 1, lado, h + raioCantos), raioCantos, raioCantos);
            }
            else
            {
                double r = Math.Min(raioCantos, Math.Min(w, h) / 2);
                geometria = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
            }
            Fundo.Clip = geometria;
            tintaSimples.Clip = geometria;
            bordaSimples.Data = geometria;
        }

        // Converte qualquer transformacao 2D do WPF numa matriz
        public static Matrix MatrizDe(GeneralTransform g)
        {
            Transform t = g as Transform;
            if (t != null)
            {
                return t.Value;
            }
            Point o = g.Transform(new Point(0, 0));
            Point x = g.Transform(new Point(1, 0));
            Point y = g.Transform(new Point(0, 1));
            return new Matrix(x.X - o.X, x.Y - o.Y, y.X - o.X, y.Y - o.Y, o.X, o.Y);
        }
    }
}
