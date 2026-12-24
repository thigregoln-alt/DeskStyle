using System;
using System.Windows;
using System.Windows.Media;

namespace Aro
{
    // Cores e fontes do Aro, conforme o tema (escuro / claro).
    public static class Tema
    {
        public static readonly FontFamily FonteTexto = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily FonteTitulo = new FontFamily("Segoe UI Variable Display, Segoe UI");
        // Icones do Windows 11 (com recurso aos do Windows 10)
        public static readonly FontFamily FonteIcones = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        // Glifos (codigos da fonte de icones)
        public const string IconePesquisa = "\uE721";
        public const string IconeFerramentas = "\uE90F";
        public const string IconeDefinicoes = "\uE713";
        public const string IconeMais = "\uE712";
        public const string IconeCalculadora = "\uE8EF";
        public const string IconeTemporizador = "\uE916";
        public const string IconeColar = "\uE77F";
        public const string IconeCamara = "\uE722";
        public const string IconeLupa = "\uE71E";
        public const string IconeContaGotas = "\uEF3C";
        public const string IconeMicrofone = "\uE720";
        public const string IconeMicrofoneDesligado = "\uEC54";
        public const string IconeEmoji = "\uE76E";
        public const string IconeGestor = "\uE9D9";
        public const string IconePasta = "\uE8B7";
        public const string IconeTerminal = "\uE756";
        public const string IconeBloquear = "\uE72E";
        public const string IconeAdicionar = "\uE710";
        public const string IconePlay = "\uE768";
        public const string IconePausa = "\uE769";
        public const string IconeSeguinte = "\uE893";
        public const string IconeAnterior = "\uE892";
        public const string IconeFixar = "\uE718";
        public const string IconeDesafixar = "\uE77A";
        public const string IconeFechar = "\uE8BB";
        public const string IconeJanela = "\uE737";
        public const string IconeWeb = "\uE774";
        public const string IconeApp = "\uECAA";
        public const string IconeIgual = "\uE94E";
        public const string IconeVisto = "\uE73E";
        public const string IconeSeta = "\uE76B";
        public const string IconeMusica = "\uE8D6";
        public const string IconeSino = "\uEA8F";
        public const string IconeBarra = "\uE75B";




        // Metodos:
        //------------------------------------------------------------------

        // "Escuro" = vidro fumado. "Claro" (predefinido) = vidro transparente como o da Apple.
        public static bool Escuro
        {
            get { return "Escuro".Equals(Definicoes.Atual.Tema); }
        }

        // O texto e sempre branco (com uma sombra suave para se ler em qualquer fundo)
        public static Color CorTexto
        {
            get { return Color.FromRgb(255, 255, 255); }
        }

        // Pinceis criados uma so vez (e "congelados": o WPF desenha-os mais depressa)
        private static readonly Brush pincelTexto = Congelar(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
        private static readonly Brush pincelTextoSuave = Congelar(new SolidColorBrush(Color.FromArgb(185, 255, 255, 255)));
        private static readonly Brush pincelRealce = Congelar(new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)));
        private static readonly Brush pincelSeparador = Congelar(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)));

        public static Brush PincelTexto
        {
            get { return pincelTexto; }
        }

        public static Brush PincelTextoSuave
        {
            get { return pincelTextoSuave; }
        }

        // Realce por baixo do que esta selecionado (linhas da pesquisa, menu...)
        public static Brush PincelRealce
        {
            get { return pincelRealce; }
        }

        public static Brush PincelSeparador
        {
            get { return pincelSeparador; }
        }

        // Sombra suave atras do texto (para ler texto branco em fundos claros)
        public static System.Windows.Media.Effects.DropShadowEffect SombraTexto()
        {
            System.Windows.Media.Effects.DropShadowEffect e = new System.Windows.Media.Effects.DropShadowEffect();
            e.Color = Colors.Black;
            e.BlurRadius = 10;
            e.ShadowDepth = 0;
            e.Opacity = 0.55;
            e.RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance;
            e.Freeze();
            return e;
        }

        public static Brush Congelar(Brush b)
        {
            b.Freeze();
            return b;
        }
    }
}
