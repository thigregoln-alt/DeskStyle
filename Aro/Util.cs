using System;
using System.Diagnostics;
using System.Reflection;

namespace Aro
{
    // Pequenas ajudas que o .NET Framework 4.8 nao tem (o .NET mais novo tinha)
    public static class Util
    {
        // Numero do nosso processo
        public static readonly uint IdProcesso = (uint)Process.GetCurrentProcess().Id;




        // Metodos:
        //------------------------------------------------------------------

        // Mete o valor entre min e max
        public static double Limitar(double valor, double min, double max)
        {
            if (max < min)
            {
                max = min;
            }
            if (valor < min)
            {
                return min;
            }
            else if (valor > max)
            {
                return max;
            }
            return valor;
        }

        public static int Limitar(int valor, int min, int max)
        {
            if (max < min)
            {
                max = min;
            }
            if (valor < min)
            {
                return min;
            }
            else if (valor > max)
            {
                return max;
            }
            return valor;
        }

        // Caminho completo do Aro.exe
        public static string CaminhoExe
        {
            get { return Assembly.GetEntryAssembly().Location; }
        }
    }
}
