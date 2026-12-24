using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Aro.Animacao;
using Aro.Janelas;
using Aro.Pesquisa;
using Aro.Vidro;

namespace Aro.Interface
{
    // A caixa de pesquisa: apps instaladas, janelas abertas, contas e web.
    public partial class JanelaAnel
    {
        private PainelVidro painelPesquisa;
        private TextBox caixaPesquisa;
        private TextBlock dicaPesquisa;
        private StackPanel listaResultados;
        private Rectangle separadorPesquisa;
        private ScaleTransform escalaPesquisa;
        private List<Resultado> resultados = new List<Resultado>();
        private List<Border> linhasResultados = new List<Border>();
        private int selecionado = 0;
        private Mola entradaPesquisa = new Mola(0, 300, 24);




        // Metodos:
        //------------------------------------------------------------------

        private void AbrirPesquisa(string inicial)
        {
            if (painelPesquisa != null)
            {
                caixaPesquisa.Text = inicial;
                caixaPesquisa.CaretIndex = inicial.Length;
                return;
            }
            modo = ModoPesquisa;
            atalho.Segurando = false;
            FecharPrevisoes();
            FecharLinha();
            FecharMenu();
            if (anel != null)
            {
                anel.Opacidade.Alvo = 0;
                anel.Entrada.Alvo = 0.88;
            }
            entradaBarra.Alvo = 0;

            double largura = Math.Min(600 * s, larguraDip - 40);
            painelPesquisa = NovoPainel(26 * s);
            painelPesquisa.Width = largura;
            painelPesquisa.Margem = 24;
            painelPesquisa.FatorSombra = 1.2;
            painelPesquisa.AplicarAparencia();

            StackPanel conteudo = new StackPanel();
            // fundo "invisivel" para os cliques dentro do painel contarem como dentro
            conteudo.Background = Brushes.Transparent;

            // linha da caixa de texto
            Grid linhaCaixa = new Grid();
            linhaCaixa.Height = 58 * s;
            linhaCaixa.ColumnDefinitions.Add(new ColumnDefinition() { Width = GridLength.Auto });
            linhaCaixa.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock lupa = Glifo(Tema.IconePesquisa, 17 * s);
            lupa.Margin = new Thickness(20 * s, 0, 12 * s, 0);
            lupa.Opacity = 0.75;
            Grid.SetColumn(lupa, 0);
            linhaCaixa.Children.Add(lupa);

            caixaPesquisa = new TextBox();
            caixaPesquisa.Background = Brushes.Transparent;
            caixaPesquisa.BorderThickness = new Thickness(0);
            caixaPesquisa.Foreground = Tema.PincelTexto;
            caixaPesquisa.CaretBrush = Tema.PincelTexto;
            caixaPesquisa.SelectionBrush = Tema.PincelTextoSuave;
            caixaPesquisa.FontFamily = Tema.FonteTexto;
            caixaPesquisa.FontSize = 19 * s;
            caixaPesquisa.VerticalAlignment = VerticalAlignment.Center;
            caixaPesquisa.Margin = new Thickness(0, 0, 18 * s, 0);
            caixaPesquisa.FocusVisualStyle = null;
            caixaPesquisa.TextChanged += (o, e) => AtualizarResultados();
            Grid.SetColumn(caixaPesquisa, 1);
            linhaCaixa.Children.Add(caixaPesquisa);

            dicaPesquisa = Texto("Pesquisar apps, janelas ou fazer contas", 19 * s, true);
            dicaPesquisa.Opacity = 0.7;
            dicaPesquisa.VerticalAlignment = VerticalAlignment.Center;
            dicaPesquisa.Margin = new Thickness(3 * s, 0, 18 * s, 0);
            Grid.SetColumn(dicaPesquisa, 1);
            linhaCaixa.Children.Add(dicaPesquisa);
            conteudo.Children.Add(linhaCaixa);

            separadorPesquisa = new Rectangle();
            separadorPesquisa.Height = 1;
            separadorPesquisa.Fill = Tema.PincelSeparador;
            separadorPesquisa.Margin = new Thickness(16 * s, 0, 16 * s, 0);
            conteudo.Children.Add(separadorPesquisa);

            listaResultados = new StackPanel();
            listaResultados.Margin = new Thickness(8 * s, 6 * s, 8 * s, 8 * s);
            conteudo.Children.Add(listaResultados);

            painelPesquisa.Children.Add(conteudo);

            double x = Util.Limitar(centro.X - largura / 2, 16, Math.Max(16, larguraDip - largura - 16));
            double y = Util.Limitar(centro.Y - 170 * s, 16, Math.Max(16, alturaDip - 520 * s));
            Colocar(painelPesquisa, x, y);
            escalaPesquisa = new ScaleTransform(0.94, 0.94);
            painelPesquisa.RenderTransformOrigin = new Point(0.5, 0);
            painelPesquisa.RenderTransform = escalaPesquisa;
            painelPesquisa.Opacity = 0;
            raiz.Children.Add(painelPesquisa);
            entradaPesquisa.Saltar(0);
            entradaPesquisa.Alvo = 1;

            caixaPesquisa.Text = inicial;
            caixaPesquisa.CaretIndex = inicial.Length;
            AtualizarResultados();

            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (caixaPesquisa != null)
                {
                    caixaPesquisa.Focus();
                    Keyboard.Focus(caixaPesquisa);
                }
            }));
        }

        private void FecharPesquisaUi()
        {
            if (painelPesquisa != null)
            {
                raiz.Children.Remove(painelPesquisa);
                RemoverPainel(painelPesquisa);
                painelPesquisa = null;
                caixaPesquisa = null;
                listaResultados = null;
                linhasResultados.Clear();
                resultados.Clear();
            }
        }

        private void PassoPesquisa(double dt)
        {
            if (painelPesquisa == null)
            {
                return;
            }
            AvancarMola(entradaPesquisa, dt);
            double e = entradaPesquisa.Valor;
            escalaPesquisa.ScaleX = 0.94 + 0.06 * e;
            escalaPesquisa.ScaleY = 0.94 + 0.06 * e;
            painelPesquisa.Opacity = Util.Limitar(e * 1.3, 0, 1);
        }

        private void AtualizarResultados()
        {
            if (caixaPesquisa == null)
            {
                return;
            }
            string texto = caixaPesquisa.Text ?? "";
            dicaPesquisa.Visibility = texto.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (texto.Trim().Length == 0)
            {
                resultados = Sugestoes();
            }
            else
            {
                resultados = IndiceApps.Procurar(texto, grupos);
            }

            listaResultados.Children.Clear();
            linhasResultados.Clear();
            for (int i = 0; i < resultados.Count; i++)
            {
                Border linha = CriarLinha(resultados[i], i);
                linhasResultados.Add(linha);
                listaResultados.Children.Add(linha);
            }
            separadorPesquisa.Visibility = resultados.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            listaResultados.Visibility = resultados.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            selecionado = 0;
            RealcarSelecionado();
        }

        // Sem texto: mostra as apps do anel (abertas e fixadas)
        private List<Resultado> Sugestoes()
        {
            List<Resultado> lista = new List<Resultado>();
            foreach (ItemAnel item in itensAnel)
            {
                GrupoApp g = item.Dados as GrupoApp;
                if (g == null)
                {
                    continue;
                }
                Resultado r = new Resultado();
                r.Grupo = g;
                r.Titulo = g.Nome;
                if (g.Aberta == true)
                {
                    r.Tipo = Resultado.TipoJanela;
                    r.Janela = g.Janelas[0];
                    r.Subtitulo = g.Janelas.Count > 1 ? g.Janelas.Count + " janelas abertas" : "Aberta";
                }
                else
                {
                    r.Tipo = Resultado.TipoApp;
                    r.Subtitulo = "Fixada";
                }
                lista.Add(r);
                if (lista.Count >= 7)
                {
                    break;
                }
            }
            return lista;
        }

        private Border CriarLinha(Resultado res, int indice)
        {
            Border linha = new Border();
            linha.CornerRadius = new CornerRadius(12 * s);
            linha.Padding = new Thickness(10 * s, 7 * s, 10 * s, 7 * s);
            linha.Background = Brushes.Transparent;
            linha.Cursor = Cursors.Hand;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(34 * s) });
            g.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });

            FrameworkElement icone;
            if (res.Grupo != null && res.Grupo.Icone != null)
            {
                Image img = new Image();
                img.Source = res.Grupo.Icone;
                img.Width = 26 * s;
                img.Height = 26 * s;
                icone = img;
            }
            else if (res.AnaliseApp != null)
            {
                Image img = new Image();
                img.Width = 26 * s;
                img.Height = 26 * s;
                string analise = res.AnaliseApp;
                // carregar o icone depois, para a escrita nao ficar lenta
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    img.Source = Icones.DaPastaDeApps(analise);
                }));
                icone = img;
            }
            else
            {
                icone = Glifo(res.Glifo ?? Tema.IconeApp, 17 * s);
            }
            icone.HorizontalAlignment = HorizontalAlignment.Left;
            icone.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icone, 0);
            g.Children.Add(icone);

            StackPanel textos = new StackPanel();
            textos.VerticalAlignment = VerticalAlignment.Center;
            TextBlock tituloLinha = Texto(res.Titulo, 14 * s);
            tituloLinha.Effect = Tema.SombraTexto();
            textos.Children.Add(tituloLinha);
            if (string.IsNullOrEmpty(res.Subtitulo) == false)
            {
                textos.Children.Add(Texto(res.Subtitulo, 11.5 * s, true));
            }
            Grid.SetColumn(textos, 1);
            g.Children.Add(textos);
            linha.Child = g;

            linha.MouseEnter += (o, e) =>
            {
                selecionado = indice;
                RealcarSelecionado();
            };
            linha.MouseLeftButtonUp += (o, e) =>
            {
                e.Handled = true;
                ExecutarResultado(res);
            };
            return linha;
        }

        private void RealcarSelecionado()
        {
            for (int i = 0; i < linhasResultados.Count; i++)
            {
                linhasResultados[i].Background = i == selecionado ? Tema.PincelRealce : Brushes.Transparent;
            }
        }

        private void TeclaNaPesquisa(Key tecla, KeyEventArgs e)
        {
            if (tecla == Key.Escape)
            {
                if (caixaPesquisa != null && caixaPesquisa.Text.Length > 0)
                {
                    caixaPesquisa.Text = "";
                }
                else
                {
                    Fechar(true, true);
                }
                e.Handled = true;
            }
            else if (tecla == Key.Down)
            {
                if (resultados.Count > 0)
                {
                    selecionado = Math.Min(selecionado + 1, resultados.Count - 1);
                    RealcarSelecionado();
                }
                e.Handled = true;
            }
            else if (tecla == Key.Up)
            {
                if (resultados.Count > 0)
                {
                    selecionado = Math.Max(selecionado - 1, 0);
                    RealcarSelecionado();
                }
                e.Handled = true;
            }
            else if (tecla == Key.Enter)
            {
                if (selecionado >= 0 && selecionado < resultados.Count)
                {
                    ExecutarResultado(resultados[selecionado]);
                }
                e.Handled = true;
            }
        }

        private void ExecutarResultado(Resultado res)
        {
            switch (res.Tipo)
            {
                case Resultado.TipoConta:
                    CopiarTexto(res.Valor);
                    MostrarAviso("Copiado: " + res.Valor, () => Fechar(false, true));
                    break;
                case Resultado.TipoWeb:
                    string q = res.Valor;
                    FazerEFechar(() => Acoes.Abrir("https://www.google.com/search?q=" + Uri.EscapeDataString(q)));
                    break;
                case Resultado.TipoJanela:
                    FecharEAtivar(res.Janela.Hwnd);
                    break;
                default:
                    if (res.AnaliseApp != null)
                    {
                        string analise = res.AnaliseApp;
                        FazerEFechar(() => Acoes.AbrirDaPastaDeApps(analise));
                    }
                    else if (res.Grupo != null)
                    {
                        GrupoApp g = res.Grupo;
                        FazerEFechar(() => Acoes.Lancar(g));
                    }
                    break;
            }
        }
    }
}
