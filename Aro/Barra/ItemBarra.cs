using System;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Aro.Animacao;
using Aro.Janelas;

namespace Aro.Barra
{
    // Uma coisa na barra de tarefas: o Iniciar, uma app, a musica, o relogio...
    public class ItemBarra
    {
        public string Chave;
        public Func<string> Etiqueta;       // texto que aparece por cima ao parar o rato (null = nao reage ao rato)
        public Action Clique;
        public Action CliqueDireito;
        public Action CliqueMeio;
        public Action<bool> Roda;           // true = para cima

        // desenho
        public Grid Visual;
        public ScaleTransform Escalar;
        public Border Realce;               // so no vidro simples (no completo e a bolha do shader)
        public Rectangle Traco;             // traco por baixo das apps abertas
        public double Largura;              // DIP
        public double X;                    // canto esquerdo (DIP), atualizado a cada frame

        // animacao
        public Mola Entrada = new Mola(0, 420, 36);       // 0 = nao existe, 1 = no sitio
        public Mola Escala = new Mola(1, 700, 30);
        public Mola LarguraTraco = new Mola(0, 520, 34);
        public Mola Luz = new Mola(0, 600, 48);
        public bool ASair = false;

        // so nas apps
        public AppFixada Fixada;            // null = nao esta fixada
        public GrupoApp Grupo;
        public Image Icone;
        public bool Atencao = false;        // a app esta a pedir atencao (pisca na barra do Windows)

        public bool EhApp
        {
            get { return Grupo != null; }
        }
    }
}
