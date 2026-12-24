using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using Aro.Nativo;

namespace Aro.Vidro
{
    // Liga o shader Vidro.hlsl ao WPF.
    // Cada propriedade daqui vai para um "registo" (c0, c1...) do shader.
    public class EfeitoVidro : ShaderEffect
    {
        private static PixelShader shaderPartilhado;
        private static PixelShader shaderBarra;

        // true = a placa grafica aguenta o shader e ele compilou.
        // false = usamos o vidro "simples" (sem refracao), ver PainelVidro.
        public static bool Disponivel;
        // true = compilou a versao completa (com a bolha liquida).
        // false = so a versao simples (a bolha e desenhada por cima, sem fundir).
        public static bool Completo;
        // true = o vidro da barra de tarefas (Barra.hlsl) tambem compilou
        public static bool BarraDisponivel;




        //Preparar (uma vez, quando o programa abre)
        //------------------------------------------------------------------

        public static void PrepararShader()
        {
            Disponivel = false;
            Completo = false;
            BarraDisponivel = false;
            try
            {
                if (RenderCapability.IsPixelShaderVersionSupported(3, 0) == false)
                {
                    Registo.Escrever("A placa grafica nao suporta pixel shader 3.0. Vidro simples ativado.");
                    return;
                }
                if ((RenderCapability.Tier >> 16) < 2)
                {
                    Registo.Escrever("O WPF esta em modo de desenho por software. Vidro simples ativado.");
                    return;
                }

                string codigo = LerCodigo("Aro.Vidro.hlsl");

                byte[] compilado;
                try
                {
                    compilado = CompiladorShader.Compilar(codigo, "main", "ps_3_0");
                    Completo = true;
                }
                catch (Exception exCompleto)
                {
                    // placa grafica mais fraca: tentar a versao simples
                    Registo.Erro(exCompleto, "Shader completo");
                    compilado = CompiladorShader.Compilar(codigo, "mainSimples", "ps_3_0");
                    Completo = false;
                }
                shaderPartilhado = CriarShader(compilado);
                Disponivel = true;
                Registo.Escrever("Shader do vidro compilado (" + (Completo ? "completo" : "simples") + ", " + compilado.Length + " bytes).");
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "PrepararShader");
                Disponivel = false;
                return;
            }

            // o vidro da barra de tarefas (se falhar, a barra usa o vidro simples)
            try
            {
                byte[] compilado = CompiladorShader.Compilar(LerCodigo("Aro.Barra.hlsl"), "main", "ps_3_0");
                shaderBarra = CriarShader(compilado);
                BarraDisponivel = true;
                Registo.Escrever("Shader da barra compilado (" + compilado.Length + " bytes).");
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Shader da barra");
            }
        }

        private static string LerCodigo(string nome)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(nome))
            using (StreamReader leitor = new StreamReader(s))
            {
                return leitor.ReadToEnd();
            }
        }

        private static PixelShader CriarShader(byte[] compilado)
        {
            PixelShader ps = new PixelShader();
            ps.SetStreamSource(new MemoryStream(compilado));
            ps.Freeze();
            return ps;
        }




        //Constructor
        //------------------------------------------------------------------

        // daBarra = usar o vidro da barra de tarefas em vez do vidro do anel
        public EfeitoVidro(bool daBarra = false)
        {
            this.PixelShader = daBarra ? shaderBarra : shaderPartilhado;
            UpdateShaderValue(InputProperty);
            UpdateShaderValue(TamanhoProperty);
            UpdateShaderValue(FormaProperty);
            UpdateShaderValue(RaioProperty);
            UpdateShaderValue(RaioInteriorProperty);
            UpdateShaderValue(RefracaoProperty);
            UpdateShaderValue(BordaProperty);
            UpdateShaderValue(BrilhoProperty);
            UpdateShaderValue(TintaProperty);
            UpdateShaderValue(SaturacaoProperty);
            UpdateShaderValue(DispersaoProperty);
            UpdateShaderValue(MargemProperty);
            UpdateShaderValue(SombraProperty);
            UpdateShaderValue(BolhaProperty);
            UpdateShaderValue(LiquidoProperty);
            UpdateShaderValue(LenteProperty);
        }




        //Propriedades (cada uma = um registo do shader)
        //------------------------------------------------------------------

        public static readonly DependencyProperty InputProperty =
            ShaderEffect.RegisterPixelShaderSamplerProperty("Input", typeof(EfeitoVidro), 0);

        public Brush Input
        {
            get { return (Brush)GetValue(InputProperty); }
            set { SetValue(InputProperty, value); }
        }

        public static readonly DependencyProperty TamanhoProperty = DependencyProperty.Register("Tamanho", typeof(Point), typeof(EfeitoVidro),
            new UIPropertyMetadata(new Point(100, 100), PixelShaderConstantCallback(0)));
        public Point Tamanho
        {
            get { return (Point)GetValue(TamanhoProperty); }
            set { SetValue(TamanhoProperty, value); }
        }

        public static readonly DependencyProperty FormaProperty = DependencyProperty.Register("Forma", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(0.0, PixelShaderConstantCallback(1)));
        public double Forma
        {
            get { return (double)GetValue(FormaProperty); }
            set { SetValue(FormaProperty, value); }
        }

        public static readonly DependencyProperty RaioProperty = DependencyProperty.Register("Raio", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(16.0, PixelShaderConstantCallback(2)));
        public double Raio
        {
            get { return (double)GetValue(RaioProperty); }
            set { SetValue(RaioProperty, value); }
        }

        public static readonly DependencyProperty RaioInteriorProperty = DependencyProperty.Register("RaioInterior", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(0.0, PixelShaderConstantCallback(3)));
        public double RaioInterior
        {
            get { return (double)GetValue(RaioInteriorProperty); }
            set { SetValue(RaioInteriorProperty, value); }
        }

        public static readonly DependencyProperty RefracaoProperty = DependencyProperty.Register("Refracao", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(14.0, PixelShaderConstantCallback(4)));
        public double Refracao
        {
            get { return (double)GetValue(RefracaoProperty); }
            set { SetValue(RefracaoProperty, value); }
        }

        public static readonly DependencyProperty BordaProperty = DependencyProperty.Register("Borda", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(20.0, PixelShaderConstantCallback(5)));
        public double Borda
        {
            get { return (double)GetValue(BordaProperty); }
            set { SetValue(BordaProperty, value); }
        }

        public static readonly DependencyProperty BrilhoProperty = DependencyProperty.Register("Brilho", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(0.55, PixelShaderConstantCallback(6)));
        public double Brilho
        {
            get { return (double)GetValue(BrilhoProperty); }
            set { SetValue(BrilhoProperty, value); }
        }

        // x, y, z = cor (0 a 1), w = quantidade
        public static readonly DependencyProperty TintaProperty = DependencyProperty.Register("Tinta", typeof(Point4D), typeof(EfeitoVidro),
            new UIPropertyMetadata(new Point4D(0.07, 0.07, 0.1, 0.38), PixelShaderConstantCallback(7)));
        public Point4D Tinta
        {
            get { return (Point4D)GetValue(TintaProperty); }
            set { SetValue(TintaProperty, value); }
        }

        public static readonly DependencyProperty SaturacaoProperty = DependencyProperty.Register("Saturacao", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(1.35, PixelShaderConstantCallback(8)));
        public double Saturacao
        {
            get { return (double)GetValue(SaturacaoProperty); }
            set { SetValue(SaturacaoProperty, value); }
        }

        public static readonly DependencyProperty DispersaoProperty = DependencyProperty.Register("Dispersao", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(0.08, PixelShaderConstantCallback(9)));
        public double Dispersao
        {
            get { return (double)GetValue(DispersaoProperty); }
            set { SetValue(DispersaoProperty, value); }
        }

        public static readonly DependencyProperty MargemProperty = DependencyProperty.Register("Margem", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(14.0, PixelShaderConstantCallback(10)));
        public double Margem
        {
            get { return (double)GetValue(MargemProperty); }
            set { SetValue(MargemProperty, value); }
        }

        public static readonly DependencyProperty SombraProperty = DependencyProperty.Register("Sombra", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(0.3, PixelShaderConstantCallback(11)));
        public double Sombra
        {
            get { return (double)GetValue(SombraProperty); }
            set { SetValue(SombraProperty, value); }
        }

        // x, y = centro da bolha (DIP, a partir do meio do elemento), z = raio (0 = sem bolha)
        public static readonly DependencyProperty BolhaProperty = DependencyProperty.Register("Bolha", typeof(Point4D), typeof(EfeitoVidro),
            new UIPropertyMetadata(new Point4D(0, 0, 0, 0), PixelShaderConstantCallback(12)));
        public Point4D Bolha
        {
            get { return (Point4D)GetValue(BolhaProperty); }
            set { SetValue(BolhaProperty, value); }
        }

        // x, y = quanto o anel engorda para o lado da bolha, z = suavidade da fusao, w = nevoa leitosa
        public static readonly DependencyProperty LiquidoProperty = DependencyProperty.Register("Liquido", typeof(Point4D), typeof(EfeitoVidro),
            new UIPropertyMetadata(new Point4D(0, 0, 1, 0), PixelShaderConstantCallback(13)));
        public Point4D Liquido
        {
            get { return (Point4D)GetValue(LiquidoProperty); }
            set { SetValue(LiquidoProperty, value); }
        }

        // ampliacao dentro da bolha
        public static readonly DependencyProperty LenteProperty = DependencyProperty.Register("Lente", typeof(double), typeof(EfeitoVidro),
            new UIPropertyMetadata(0.1, PixelShaderConstantCallback(14)));
        public double Lente
        {
            get { return (double)GetValue(LenteProperty); }
            set { SetValue(LenteProperty, value); }
        }
    }
}
