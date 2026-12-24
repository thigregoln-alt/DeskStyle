using System;

namespace Aro.Animacao
{
    // Uma mola: o Valor corre atras do Alvo como se estivesse preso por um elastico.
    // E isto que da o movimento "vivo" (passa um bocadinho do sitio e volta),
    // igual as animacoes da Apple.
    //
    // Rigidez     = forca do elastico (maior = mais rapido)
    // Amortecimento = travao (menor = salta mais)
    public class Mola
    {
        public double Valor;
        public double Alvo;
        public double Velocidade;
        public double Rigidez;
        public double Amortecimento;




        //Constructor
        //------------------------------------------------------------------

        public Mola(double valorInicial, double rigidez = 260, double amortecimento = 24)
        {
            this.Valor = valorInicial;
            this.Alvo = valorInicial;
            this.Velocidade = 0;
            this.Rigidez = rigidez;
            this.Amortecimento = amortecimento;
        }




        // Metodos:
        //------------------------------------------------------------------

        // Avanca dt segundos. Divide em passos pequenos para nao "explodir".
        public void Passo(double dt)
        {
            if (Parada == true)
            {
                Valor = Alvo;
                Velocidade = 0;
                return;
            }
            int passos = (int)Math.Ceiling(dt / 0.004);
            if (passos < 1)
            {
                passos = 1;
            }
            double h = dt / passos;
            for (int i = 0; i < passos; i++)
            {
                double forca = -Rigidez * (Valor - Alvo) - Amortecimento * Velocidade;
                Velocidade += forca * h;
                Valor += Velocidade * h;
            }
        }

        // Salta logo para o valor (sem animacao)
        public void Saltar(double v)
        {
            Valor = v;
            Alvo = v;
            Velocidade = 0;
        }

        public bool Parada
        {
            get { return Math.Abs(Valor - Alvo) < 0.0005 && Math.Abs(Velocidade) < 0.002; }
        }
    }
}
