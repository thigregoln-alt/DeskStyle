using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Aro.Janelas;
using Aro.Nativo;

namespace Aro.Barra
{
    // O rato na barra: a bolha de vidro que desliza para o item, a etiqueta por cima, os cliques e os menus.
    // Tambem a tira invisivel no fundo do ecra, que traz a barra de volta quando ela esta escondida.
    public partial class JanelaBarra
    {
        private ItemBarra sobRato;
        private ItemBarra carregado;            // onde o botao do rato desceu
        private double ratoX = 0;
        private MenuBarra menu;

        private DispatcherTimer esperaEtiqueta;
        private ItemBarra itemEtiqueta;
        private DateTime etiquetaFechou = DateTime.MinValue;

        private bool revelada = false;          // escondida por uma janela, mas o rato foi busca-la
        private DispatcherTimer esperaRevelar;
        private DispatcherTimer esperaLargar;




        //Passar o rato
        //------------------------------------------------------------------

        private void LigarRato()
        {
            raiz.MouseMove += (o, e) => AoMexer(e.GetPosition(raiz).X);
            raiz.MouseLeave += (o, e) => AoSair();
            raiz.MouseLeftButtonDown += (o, e) =>
            {
                carregado = sobRato;
                if (carregado != null)
                {
                    carregado.Escala.Alvo = 0.86;
                    ComecarDesenho();
                }
                FecharEtiqueta();
            };
            raiz.MouseLeftButtonUp += (o, e) =>
            {
                ItemBarra it = carregado;
                SoltarCarregado();
                if (it != null && it == sobRato && it.Clique != null)
                {
                    it.Clique();
                }
            };
            raiz.MouseRightButtonUp += (o, e) =>
            {
                FecharEtiqueta();
                if (sobRato != null && sobRato.CliqueDireito != null)
                {
                    sobRato.CliqueDireito();
                }
                else
                {
                    AbrirMenuDaBarra();
                }
            };
            raiz.MouseDown += (o, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle && sobRato != null && sobRato.CliqueMeio != null)
                {
                    sobRato.CliqueMeio();
                }
            };
            raiz.MouseWheel += (o, e) =>
            {
                if (sobRato != null && sobRato.Roda != null)
                {
                    sobRato.Roda(e.Delta > 0);
                }
            };

            esperaEtiqueta = new DispatcherTimer();
            esperaEtiqueta.Interval = TimeSpan.FromMilliseconds(450);
            esperaEtiqueta.Tick += (o, e) =>
            {
                esperaEtiqueta.Stop();
                AbrirEtiqueta();
            };

            esperaLargar = new DispatcherTimer();
            esperaLargar.Interval = TimeSpan.FromMilliseconds(550);
            esperaLargar.Tick += (o, e) =>
            {
                esperaLargar.Stop();
                if (revelada == true && raiz.IsMouseOver == false && menu == null)
                {
                    revelada = false;
                    AtualizarVisibilidade();
                }
            };
        }

        private void AoMexer(double x)
        {
            esperaLargar.Stop();
            ratoX = x;
            luzForca.Alvo = 1;
            ItemBarra novo = null;
            foreach (ItemBarra it in itens)
            {
                if (it.Etiqueta != null && it.ASair == false && x >= it.X && x < it.X + it.Largura)
                {
                    novo = it;
                }
            }
            if (novo != sobRato)
            {
                MudarSobRato(novo);
            }
            ComecarDesenho();
        }

        private void AoSair()
        {
            SoltarCarregado();
            MudarSobRato(null);
            luzForca.Alvo = 0;
            ComecarDesenho();
            if (revelada == true)
            {
                esperaLargar.Stop();
                esperaLargar.Start();
            }
        }

        private void LargarRato()
        {
            if (sobRato != null || luzForca.Alvo != 0)
            {
                AoSair();
            }
        }

        private void SoltarCarregado()
        {
            if (carregado != null)
            {
                carregado.Escala.Alvo = carregado == sobRato ? 1.07 : 1;
                carregado = null;
                ComecarDesenho();
            }
        }

        private void MudarSobRato(ItemBarra novo)
        {
            if (sobRato != null)
            {
                sobRato.Escala.Alvo = 1;
                sobRato.Luz.Alvo = 0;
            }
            sobRato = novo;
            if (novo == null)
            {
                bolhaForca.Alvo = 0;
                FecharEtiqueta();
                return;
            }

            // vinda de fora, a bolha nasce logo no sitio; de um item para o outro, desliza
            if (bolhaForca.Valor < 0.05)
            {
                bolhaX.Saltar(novo.X + novo.Largura / 2);
                bolhaLargura.Saltar((novo.Largura - 4) * 0.8);
            }
            bolhaForca.Alvo = 1;
            novo.Escala.Alvo = 1.07;
            novo.Luz.Alvo = 1;

            // a primeira etiqueta espera um pouco; as seguintes trocam logo
            bool recente = etiqueta.Aberta == true || (DateTime.UtcNow - etiquetaFechou).TotalMilliseconds < 300;
            esperaEtiqueta.Stop();
            if (recente == true)
            {
                AbrirEtiqueta();
            }
            else
            {
                esperaEtiqueta.Start();
            }
        }




        //Etiqueta
        //------------------------------------------------------------------

        private void AbrirEtiqueta()
        {
            if (sobRato == null || menu != null || noEcra == false)
            {
                return;
            }
            string texto = sobRato.Etiqueta();
            if (string.IsNullOrWhiteSpace(texto) == true)
            {
                FecharEtiqueta();
                return;
            }
            itemEtiqueta = sobRato;
            double x = faixa.Left + (sobRato.X + sobRato.Largura / 2) * escala;
            etiqueta.Mostrar(texto, x, faixa.Top, escala);
        }

        private void FecharEtiqueta()
        {
            esperaEtiqueta.Stop();
            itemEtiqueta = null;
            if (etiqueta.Aberta == true)
            {
                etiquetaFechou = DateTime.UtcNow;
                etiqueta.Esconder();
            }
        }

        // O que a etiqueta aberta diz mudou (volume, musica...)
        private void RefrescarEtiqueta()
        {
            if (itemEtiqueta != null && etiqueta.Aberta == true)
            {
                string texto = itemEtiqueta.Etiqueta();
                if (string.IsNullOrWhiteSpace(texto) == false)
                {
                    etiqueta.MudarTexto(texto);
                }
            }
        }




        //Menus
        //------------------------------------------------------------------

        private void AbrirMenu(ItemBarra item, List<OpcaoMenu> opcoes)
        {
            FecharEtiqueta();
            if (menu != null)
            {
                menu.Fechar();
            }
            MenuBarra novo = new MenuBarra(opcoes);
            menu = novo;
            novo.Closed += (o, e) =>
            {
                if (menu == novo)
                {
                    menu = null;
                }
                if (revelada == true)
                {
                    esperaLargar.Stop();
                    esperaLargar.Start();
                }
            };
            double x = item != null ? item.X + item.Largura / 2 : ratoX;
            novo.Abrir(faixa.Left + x * escala, faixa.Top + 6 * escala, monitor);
        }

        // Botao direito num sitio vazio da barra (ou no Iniciar)
        private void AbrirMenuDaBarra()
        {
            List<OpcaoMenu> opcoes = new List<OpcaoMenu>();
            opcoes.Add(new OpcaoMenu(Tema.IconeGestor, "Gestor de Tarefas", () => Acoes.Abrir("taskmgr.exe")));
            opcoes.Add(new OpcaoMenu(Tema.IconeDefinicoes, "Definições do Windows", () => Acoes.Abrir("ms-settings:")));
            opcoes.Add(new OpcaoMenu(null, null, null));
            opcoes.Add(new OpcaoMenu(Tema.IconeBarra, "Personalizar a barra", () => App.AbrirDefinicoes(true)));
            opcoes.Add(new OpcaoMenu(Tema.IconeJanela, "Voltar à barra do Windows", () => App.MudarBarra(false)));
            AbrirMenu(null, opcoes);
        }




        //Tira no fundo do ecra
        //------------------------------------------------------------------

        // Um pixel de altura, quase transparente: so serve para sentir o rato encostado ao fundo
        private void CriarTiraFundo()
        {
            tiraFundo = new Window();
            tiraFundo.Title = "Aro";
            tiraFundo.WindowStyle = WindowStyle.None;
            tiraFundo.ResizeMode = ResizeMode.NoResize;
            tiraFundo.AllowsTransparency = true;
            tiraFundo.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            tiraFundo.ShowInTaskbar = false;
            tiraFundo.ShowActivated = false;
            tiraFundo.Topmost = true;
            tiraFundo.Focusable = false;
            tiraFundo.Left = -32000;
            tiraFundo.Top = -32000;
            tiraFundo.Width = 1;
            tiraFundo.Height = 1;
            IntPtr h = new WindowInteropHelper(tiraFundo).EnsureHandle();
            Win32.MudarEstiloEx(h, Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE, Win32.WS_EX_APPWINDOW);

            esperaRevelar = new DispatcherTimer();
            esperaRevelar.Interval = TimeSpan.FromMilliseconds(110);
            esperaRevelar.Tick += (o, e) =>
            {
                esperaRevelar.Stop();
                if (tiraFundo.IsMouseOver == true && Mouse.LeftButton == MouseButtonState.Released)
                {
                    revelada = true;
                    AtualizarVisibilidade();
                    // se o rato nem chegar a entrar na barra, volta a esconder-se
                    esperaLargar.Stop();
                    esperaLargar.Start();
                }
            };
            tiraFundo.MouseEnter += (o, e) => esperaRevelar.Start();
            tiraFundo.MouseLeave += (o, e) => esperaRevelar.Stop();
        }

        private void AtualizarTiraFundo()
        {
            bool precisa = coberta == true && ecraInteiro == false && noEcra == false && aEspreitar == false;
            if (precisa == true && tiraFundo.IsVisible == false)
            {
                tiraFundo.Show();
                PosicionarTiraFundo();
            }
            else if (precisa == false && tiraFundo.IsVisible == true)
            {
                esperaRevelar.Stop();
                tiraFundo.Hide();
            }
        }

        private void PosicionarTiraFundo()
        {
            if (tiraFundo.IsVisible == true)
            {
                IntPtr h = new WindowInteropHelper(tiraFundo).Handle;
                Win32.SetWindowPos(h, Win32.HWND_TOPMOST, monitor.Left, monitor.Bottom - 1, monitor.Largura, 1, Win32.SWP_NOACTIVATE);
            }
        }
    }
}
