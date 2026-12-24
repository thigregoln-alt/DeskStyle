using System;
using System.Runtime.CompilerServices;
using Aro.Barra;

namespace Aro
{
    // O primeiro codigo a correr. Quase sempre abre o Aro normal.
    // Com "--vigia" e so o ajudante que repoe a barra do Windows se o Aro falhar (ver BarraWindows.cs):
    // nesse caso nem se carrega o WPF, para gastar o minimo.
    public static class Programa
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 2 && BarraWindows.ArgumentoVigia.Equals(args[0]))
            {
                BarraWindows.Vigiar(args[1]);
                return;
            }
            AbrirAro();
        }

        // (a parte, para o WPF so ser carregado quando e mesmo preciso)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AbrirAro()
        {
            App app = new App();
            app.InitializeComponent();
            app.Run();
            // se fechou para se atualizar, abre a versao nova
            Atualizador.Terminar();
        }
    }
}
