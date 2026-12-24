using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Aro.Nativo;

namespace Aro.Barra
{
    // A etiqueta escura que aparece por cima da barra ao parar o rato num item
    // (ex.: "Ethernet · Volume 98%"). O rato passa atraves dela.
    public class EtiquetaBarra : Window
    {
        private const double LarguraJanela = 460;
        private const double AlturaJanela = 48;

        private Border pilula;
        private TextBlock texto;
        private TranslateTransform subir = new TranslateTransform();
        private IntPtr hwnd;

        public bool Aberta = false;




        //Constructor
        //------------------------------------------------------------------

        public EtiquetaBarra()
        {
            this.Title = "Aro";
            this.WindowStyle = WindowStyle.None;
            this.ResizeMode = ResizeMode.NoResize;
            this.AllowsTransparency = true;
            this.Background = Brushes.Transparent;
            this.ShowInTaskbar = false;
            this.ShowActivated = false;
            this.Topmost = true;
            this.Focusable = false;
            this.IsHitTestVisible = false;
            this.Width = LarguraJanela;
            this.Height = AlturaJanela;
            this.Left = -32000;
            this.Top = -32000;

            texto = new TextBlock();
            texto.FontFamily = Tema.FonteTexto;
            texto.FontSize = 12.5;
            texto.FontWeight = FontWeights.SemiBold;
            texto.Foreground = Tema.PincelTexto;
            texto.TextTrimming = TextTrimming.CharacterEllipsis;
            texto.MaxWidth = 400;

            pilula = new Border();
            pilula.CornerRadius = new CornerRadius(12);
            pilula.Padding = new Thickness(13, 6, 13, 7);
            pilula.Background = Tema.Congelar(new SolidColorBrush(Color.FromArgb(0xF2, 0x12, 0x12, 0x15)));
            pilula.BorderBrush = Tema.Congelar(new SolidColorBrush(Color.FromArgb(0x1E, 255, 255, 255)));
            pilula.BorderThickness = new Thickness(1);
            pilula.HorizontalAlignment = HorizontalAlignment.Center;
            pilula.VerticalAlignment = VerticalAlignment.Bottom;
            pilula.Margin = new Thickness(0, 0, 0, 6);
            pilula.RenderTransform = subir;
            pilula.Opacity = 0;
            pilula.Child = texto;
            this.Content = pilula;
        }




        // Metodos:
        //------------------------------------------------------------------

        public void Preparar()
        {
            hwnd = new WindowInteropHelper(this).EnsureHandle();
            Win32.MudarEstiloEx(hwnd, Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_NOACTIVATE, Win32.WS_EX_APPWINDOW);
        }

        // centroX e fundoY em pixeis do ecra: o meio do item e o cimo da barra
        public void Mostrar(string oQue, double centroX, double fundoY, double escala)
        {
            bool jaAberta = Aberta;
            Aberta = true;
            texto.Text = oQue;
            if (this.IsVisible == false)
            {
                this.Show();
            }
            int w = (int)Math.Round(LarguraJanela * escala);
            int h = (int)Math.Round(AlturaJanela * escala);
            Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, (int)Math.Round(centroX - w / 2.0), (int)Math.Round(fundoY - h), w, h, Win32.SWP_NOACTIVATE);

            if (Definicoes.Atual.Animacoes == false)
            {
                pilula.BeginAnimation(OpacityProperty, null);
                subir.BeginAnimation(TranslateTransform.YProperty, null);
                pilula.Opacity = 1;
                subir.Y = 0;
                return;
            }
            Animar(pilula, OpacityProperty, 1, 130, null);
            if (jaAberta == false)
            {
                DoubleAnimation y = new DoubleAnimation(5, 0, TimeSpan.FromMilliseconds(190));
                y.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                subir.BeginAnimation(TranslateTransform.YProperty, y);
            }
        }

        // Muda so o texto (ex.: o volume a mudar com a etiqueta aberta)
        public void MudarTexto(string oQue)
        {
            texto.Text = oQue;
        }

        public void Esconder()
        {
            if (Aberta == false)
            {
                return;
            }
            Aberta = false;
            if (Definicoes.Atual.Animacoes == false)
            {
                this.Hide();
                return;
            }
            Animar(pilula, OpacityProperty, 0, 110, () =>
            {
                if (Aberta == false)
                {
                    this.Hide();
                }
            });
        }

        private static void Animar(UIElement e, DependencyProperty p, double para, double ms, Action fim)
        {
            DoubleAnimation a = new DoubleAnimation(para, TimeSpan.FromMilliseconds(ms));
            if (fim != null)
            {
                a.Completed += (o, x) => fim();
            }
            e.BeginAnimation(p, a);
        }
    }
}
