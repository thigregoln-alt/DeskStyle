using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Aro.Nativo;

namespace Aro.Barra
{
    public class OpcaoMenu
    {
        public string Glifo;
        public string Texto;
        public Action Acao;             // null = linha de separacao

        public OpcaoMenu(string glifo, string texto, Action acao)
        {
            this.Glifo = glifo;
            this.Texto = texto;
            this.Acao = acao;
        }
    }

    // Menu por cima da barra: botao direito num item, ou a lista de janelas de uma app.
    // Fecha ao escolher, ao clicar fora ou com o Esc.
    public class MenuBarra : Window
    {
        private const double Folga = 14;    // espaco a volta, para a sombra

        private bool aFechar = false;
        private Border caixa;




        //Constructor
        //------------------------------------------------------------------

        public MenuBarra(List<OpcaoMenu> opcoes)
        {
            this.Title = "Aro";
            this.WindowStyle = WindowStyle.None;
            this.ResizeMode = ResizeMode.NoResize;
            this.AllowsTransparency = true;
            this.Background = Brushes.Transparent;
            this.ShowInTaskbar = false;
            this.Topmost = true;
            this.SizeToContent = SizeToContent.WidthAndHeight;
            this.WindowStartupLocation = WindowStartupLocation.Manual;
            this.Left = -32000;
            this.Top = -32000;

            StackPanel lista = new StackPanel();
            lista.Margin = new Thickness(5);
            foreach (OpcaoMenu o in opcoes)
            {
                lista.Children.Add(o.Acao == null ? Separador() : Linha(o));
            }

            caixa = new Border();
            caixa.CornerRadius = new CornerRadius(14);
            caixa.Background = Tema.Congelar(new SolidColorBrush(Color.FromArgb(0xF4, 0x14, 0x15, 0x19)));
            caixa.BorderBrush = Tema.Congelar(new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)));
            caixa.BorderThickness = new Thickness(1);
            caixa.Margin = new Thickness(Folga);
            caixa.Child = lista;
            System.Windows.Media.Effects.DropShadowEffect sombra = new System.Windows.Media.Effects.DropShadowEffect();
            sombra.BlurRadius = 14;
            sombra.ShadowDepth = 3;
            sombra.Direction = 270;
            sombra.Opacity = 0.45;
            sombra.Freeze();
            caixa.Effect = sombra;
            this.Content = caixa;

            this.Deactivated += (o, e) => Fechar();
            this.PreviewKeyDown += (o, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Fechar();
                }
            };
            this.Closing += (o, e) => aFechar = true;
        }




        // Metodos:
        //------------------------------------------------------------------

        // centroX e fundoY em pixeis do ecra; limites = monitor
        public void Abrir(double centroX, double fundoY, Win32.RECT limites)
        {
            IntPtr hwnd = new WindowInteropHelper(this).EnsureHandle();
            Win32.MudarEstiloEx(hwnd, Win32.WS_EX_TOOLWINDOW, Win32.WS_EX_APPWINDOW);
            this.Show();
            Win32.RECT r;
            Win32.GetWindowRect(hwnd, out r);
            int x = Util.Limitar((int)Math.Round(centroX - r.Largura / 2.0), limites.Left, limites.Right - r.Largura);
            int y = (int)Math.Round(fundoY - r.Altura);
            Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, x, y, 0, 0, Win32.SWP_NOSIZE);
            // precisa do foco para se fechar quando se clica fora
            Aro.Janelas.Acoes.ForcarFrente(hwnd);

            if (Definicoes.Atual.Animacoes == true)
            {
                TranslateTransform subir = new TranslateTransform();
                caixa.RenderTransform = subir;
                DoubleAnimation a = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(180));
                a.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                subir.BeginAnimation(TranslateTransform.YProperty, a);
                caixa.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
            }
        }

        public void Fechar()
        {
            if (aFechar == true)
            {
                return;
            }
            aFechar = true;
            // (depois: o WPF nao deixa fechar uma janela a meio de ela perder o foco)
            Dispatcher.BeginInvoke(new Action(() => this.Close()));
        }

        private UIElement Linha(OpcaoMenu o)
        {
            TextBlock glifo = new TextBlock();
            glifo.Text = o.Glifo;
            glifo.FontFamily = Tema.FonteIcones;
            glifo.FontSize = 13;
            glifo.Width = 26;
            glifo.Foreground = Tema.PincelTexto;
            glifo.VerticalAlignment = VerticalAlignment.Center;

            TextBlock texto = new TextBlock();
            texto.Text = o.Texto;
            texto.FontFamily = Tema.FonteTexto;
            texto.FontSize = 13;
            texto.Foreground = Tema.PincelTexto;
            texto.TextTrimming = TextTrimming.CharacterEllipsis;
            texto.MaxWidth = 320;
            texto.VerticalAlignment = VerticalAlignment.Center;

            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            sp.Children.Add(glifo);
            sp.Children.Add(texto);

            Border b = new Border();
            b.CornerRadius = new CornerRadius(9);
            b.Padding = new Thickness(11, 7, 18, 8);
            b.MinWidth = 170;
            b.Background = Brushes.Transparent;
            b.Child = sp;
            b.MouseEnter += (s, e) => b.Background = Tema.PincelRealce;
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) =>
            {
                Fechar();
                Action acao = o.Acao;
                Dispatcher.BeginInvoke(new Action(() => acao()));
            };
            return b;
        }

        private static UIElement Separador()
        {
            Border b = new Border();
            b.Height = 1;
            b.Margin = new Thickness(10, 5, 10, 5);
            b.Background = Tema.PincelSeparador;
            return b;
        }
    }
}
