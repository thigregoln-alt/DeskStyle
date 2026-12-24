using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Aro.Janelas;
using Aro.Media;
using Aro.Nativo;

namespace Aro.Barra
{
    // O que esta na barra, da esquerda para a direita:
    // Iniciar, apps (fixadas e abertas), musica a tocar, icones escondidos, rede + volume + bateria, relogio e notificacoes.
    public partial class JanelaBarra
    {
        private const double LarguraApp = 47;
        private const double LarguraAppMinima = 30;
        private const double TamanhoIcone = 27;

        private static readonly CultureInfo Lingua = CultureInfo.GetCultureInfo("pt-PT");
        private static readonly Brush PincelAtencao = Tema.Congelar(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x20)));

        private List<ItemBarra> itens = new List<ItemBarra>();
        private ItemBarra itemMedia;
        private ItemBarra itemSistema;
        private ItemBarra itemRelogio;
        private ItemBarra separadorApps;
        private Border capa;
        private TextBlock glifoCapa;
        private TextBlock glifoPlay;
        private TextBlock glifoRede;
        private TextBlock glifoVolume;
        private TextBlock glifoBateria;
        private TextBlock textoHora;
        private TextBlock textoData;
        private DispatcherTimer relogio;




        //Criar
        //------------------------------------------------------------------

        private void CriarItens()
        {
            ItemBarra iniciar = NovoItem("iniciar", 46, DesenhoIniciar(), () => "Iniciar");
            iniciar.Clique = () => Win32.PremirTecla(Win32.VK_LWIN);
            iniciar.CliqueDireito = () => Win32.PremirWinMais(Win32.VK_X);
            itens.Add(iniciar);

            separadorApps = NovoSeparador();
            itens.Add(separadorApps);

            ItemBarra seta = NovoItem("seta", 28, Glifo(Tema.IconeSeta, 11), () => "Ícones escondidos");
            seta.Clique = () => EspreitarBarraWindows();
            itens.Add(seta);

            // rede, volume e bateria: um so item, como no Windows 11
            StackPanel sistema = new StackPanel();
            sistema.Orientation = Orientation.Horizontal;
            sistema.HorizontalAlignment = HorizontalAlignment.Center;
            sistema.VerticalAlignment = VerticalAlignment.Center;
            glifoRede = Glifo("", 16);
            glifoVolume = Glifo("", 16);
            glifoVolume.Margin = new Thickness(11, 0, 0, 0);
            glifoBateria = Glifo("", 17);
            glifoBateria.Margin = new Thickness(11, 0, 0, 0);
            sistema.Children.Add(glifoRede);
            sistema.Children.Add(glifoVolume);
            sistema.Children.Add(glifoBateria);
            itemSistema = NovoItem("sistema", 70, sistema, () => EtiquetaSistema());
            itemSistema.Clique = () => Win32.PremirWinMais(Win32.VK_A);
            itemSistema.CliqueMeio = () => Win32.PremirTecla(Win32.VK_VOLUME_MUTE);
            itemSistema.CliqueDireito = () => AbrirMenuSistema();
            itemSistema.Roda = (cima) => Win32.PremirTecla(cima ? Win32.VK_VOLUME_UP : Win32.VK_VOLUME_DOWN);
            itens.Add(itemSistema);

            StackPanel horas = new StackPanel();
            horas.VerticalAlignment = VerticalAlignment.Center;
            textoHora = Texto(12.5, true);
            textoData = Texto(11, false);
            textoData.Margin = new Thickness(0, 1, 0, 0);
            horas.Children.Add(textoHora);
            horas.Children.Add(textoData);
            itemRelogio = NovoItem("relogio", 84, horas, () => PrimeiraMaiuscula(DateTime.Now.ToString("dddd, d 'de' MMMM 'de' yyyy", Lingua)));
            itemRelogio.Clique = () => AbrirNotificacoes();
            itens.Add(itemRelogio);

            ItemBarra sino = NovoItem("sino", 42, Glifo(Tema.IconeSino, 16), () => "Notificações");
            sino.Clique = () => AbrirNotificacoes();
            itens.Add(sino);

            foreach (ItemBarra it in itens)
            {
                // os itens fixos entram com a barra, sem crescer um a um
                it.Entrada.Saltar(1);
            }

            relogio = new DispatcherTimer(DispatcherPriority.Background);
            relogio.Tick += (o, e) =>
            {
                AtualizarRelogio();
                estado.Atualizar();
            };
            AtualizarRelogio();
            AoMudarEstado();

            ControloMedia.Mudou += AtualizarMedia;
            AtualizarMedia();
            CopiarAppsDoWindows();
            AtualizarApps();
        }

        private void DesligarItens()
        {
            ControloMedia.Mudou -= AtualizarMedia;
            ControloMedia.PedirCapa(false);
            if (relogio != null)
            {
                relogio.Stop();
            }
            if (menu != null)
            {
                menu.Fechar();
            }
        }

        private ItemBarra NovoItem(string chave, double largura, UIElement dentro, Func<string> texto)
        {
            ItemBarra it = new ItemBarra();
            it.Chave = chave;
            it.Largura = largura;
            it.Etiqueta = texto;

            Grid g = new Grid();
            g.Width = largura;
            g.Height = Altura;
            if (vidro.TemEfeito == false && texto != null)
            {
                // vidro simples: o realce e um retangulo claro por item
                Border realce = new Border();
                realce.Margin = new Thickness(2, 4, 2, 4);
                realce.CornerRadius = new CornerRadius(11);
                realce.Background = Tema.PincelRealce;
                realce.Opacity = 0;
                it.Realce = realce;
                g.Children.Add(realce);
            }
            Grid caixa = new Grid();
            it.Escalar = new ScaleTransform(1, 1);
            caixa.RenderTransformOrigin = new Point(0.5, 0.5);
            caixa.RenderTransform = it.Escalar;
            caixa.Children.Add(dentro);
            g.Children.Add(caixa);
            it.Visual = g;
            it.Entrada.Alvo = 1;
            camadaItens.Children.Add(g);
            return it;
        }

        private ItemBarra NovoSeparador()
        {
            Rectangle linha = new Rectangle();
            linha.Width = 1;
            linha.Height = 22;
            linha.Fill = Tema.PincelSeparador;
            linha.HorizontalAlignment = HorizontalAlignment.Center;
            linha.VerticalAlignment = VerticalAlignment.Center;
            return NovoItem("separador", 15, linha, null);
        }

        private static TextBlock Glifo(string g, double tamanho)
        {
            TextBlock tb = new TextBlock();
            tb.Text = g;
            tb.FontFamily = Tema.FonteIcones;
            tb.FontSize = tamanho;
            tb.Foreground = Tema.PincelTexto;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.VerticalAlignment = VerticalAlignment.Center;
            return tb;
        }

        private static TextBlock Texto(double tamanho, bool forte)
        {
            TextBlock tb = new TextBlock();
            tb.FontFamily = Tema.FonteTexto;
            tb.FontSize = tamanho;
            tb.FontWeight = forte ? FontWeights.SemiBold : FontWeights.Normal;
            tb.Foreground = forte ? Tema.PincelTexto : Tema.PincelTextoSuave;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            return tb;
        }

        // Quatro quadrados brancos
        private static UIElement DesenhoIniciar()
        {
            Canvas c = new Canvas();
            c.Width = 20;
            c.Height = 20;
            c.HorizontalAlignment = HorizontalAlignment.Center;
            c.VerticalAlignment = VerticalAlignment.Center;
            for (int i = 0; i < 4; i++)
            {
                Rectangle q = new Rectangle();
                q.Width = 9.25;
                q.Height = 9.25;
                q.RadiusX = 1.6;
                q.RadiusY = 1.6;
                q.Fill = Tema.PincelTexto;
                Canvas.SetLeft(q, i % 2 * 10.75);
                Canvas.SetTop(q, i / 2 * 10.75);
                c.Children.Add(q);
            }
            return c;
        }

        private static string PrimeiraMaiuscula(string t)
        {
            return t.Length > 0 ? char.ToUpper(t[0], Lingua) + t.Substring(1) : t;
        }




        //Apps
        //------------------------------------------------------------------

        // Junta as apps fixadas com as janelas abertas. Quem ja la esta nao muda de lugar.
        private void AtualizarApps()
        {
            List<GrupoApp> abertos;
            try
            {
                abertos = ListaJanelas.ObterGrupos();
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Barra.AtualizarApps");
                return;
            }

            List<ItemBarra> ficam = new List<ItemBarra>();

            // 1) fixadas, pela ordem delas
            foreach (AppFixada f in Definicoes.Atual.AppsBarra)
            {
                AppFixada fixada = f;
                GrupoApp g = abertos.Find(a => EhAMesma(fixada, a));
                if (g != null)
                {
                    abertos.Remove(g);
                }
                else
                {
                    g = new GrupoApp();
                    g.Chave = f.Chave;
                    g.Nome = f.Nome;
                    g.Caminho = f.Caminho;
                    g.Aumid = f.Aumid;
                }
                ItemBarra it = ProcurarApp(f.Chave) ?? ProcurarApp(g.Chave) ?? NovaApp(g);
                it.Chave = f.Chave;
                it.Fixada = f;
                it.Grupo = g;
                ficam.Add(it);
            }

            // 2) as que ja estavam abertas, no mesmo lugar; 3) as novas, no fim
            foreach (ItemBarra it in itens)
            {
                if (it.EhApp == true && it.ASair == false && ficam.Contains(it) == false)
                {
                    ItemBarra item = it;
                    GrupoApp g = abertos.Find(a => a.Chave.Equals(item.Grupo.Chave, StringComparison.OrdinalIgnoreCase));
                    if (g != null)
                    {
                        abertos.Remove(g);
                        it.Chave = g.Chave;
                        it.Fixada = null;
                        it.Grupo = g;
                        ficam.Add(it);
                    }
                }
            }
            // (o Windows da as janelas da mais recente para a mais antiga: ao contrario, a ultima a abrir fica no fim)
            for (int i = abertos.Count - 1; i >= 0; i--)
            {
                ficam.Add(NovaApp(abertos[i]));
            }

            // por na barra pela ordem certa; as que fecharam encolhem no sitio onde estavam
            List<ItemBarra> nova = new List<ItemBarra>();
            int inicio = itens.FindIndex(i => i.EhApp == false) + 1;    // a seguir ao Iniciar
            nova.AddRange(itens.GetRange(0, inicio));
            nova.AddRange(ficam);
            int lugar = inicio;
            for (int i = inicio; i < itens.Count; i++)
            {
                ItemBarra it = itens[i];
                if (it.EhApp == false)
                {
                    nova.Add(it);
                }
                else if (ficam.Contains(it) == false)
                {
                    it.ASair = true;
                    it.Entrada.Alvo = 0;
                    nova.Insert(Math.Min(lugar, nova.Count), it);
                }
                lugar++;
            }
            itens = nova;
            if (sobRato != null && sobRato.ASair == true)
            {
                MudarSobRato(null);
            }

            // muitas apps: apertar os icones para a barra caber no ecra
            double resto = Folga * 2 + 24;
            foreach (ItemBarra it in itens)
            {
                resto += it.EhApp ? 0 : it.Largura;
            }
            double largura = ficam.Count > 0 ? Util.Limitar((larguraDip - resto) / ficam.Count, LarguraAppMinima, LarguraApp) : LarguraApp;
            List<GrupoApp> semIcone = new List<GrupoApp>();
            foreach (ItemBarra it in ficam)
            {
                it.Largura = largura;
                it.Visual.Width = largura;
                if (it.Icone.Source == null)
                {
                    it.Icone.Source = Icones.JaCarregado(it.Grupo);
                    if (it.Icone.Source == null)
                    {
                        semIcone.Add(it.Grupo);
                    }
                }
            }
            if (semIcone.Count > 0)
            {
                Icones.CarregarEmFundo(semIcone, (g) =>
                {
                    ItemBarra it = itens.Find(i => i.EhApp == true && i.Grupo.Chave.Equals(g.Chave, StringComparison.OrdinalIgnoreCase));
                    if (it != null)
                    {
                        it.Icone.Source = g.Icone;
                    }
                });
            }
            MarcarAppAtiva();
            RefrescarEtiqueta();
            ComecarDesenho();
        }

        private ItemBarra ProcurarApp(string chave)
        {
            return itens.Find(i => i.EhApp == true && i.ASair == false
                && (i.Chave.Equals(chave, StringComparison.OrdinalIgnoreCase) || i.Grupo.Chave.Equals(chave, StringComparison.OrdinalIgnoreCase)));
        }

        // A app fixada e esta janela sao a mesma app? (o atalho pode nao dizer o ID, so o programa)
        private static bool EhAMesma(AppFixada f, GrupoApp g)
        {
            if (f.Chave.Equals(g.Chave, StringComparison.OrdinalIgnoreCase) == true)
            {
                return true;
            }
            return f.Aumid == null && f.Caminho != null && f.Caminho.Equals(g.Caminho, StringComparison.OrdinalIgnoreCase);
        }

        private ItemBarra NovaApp(GrupoApp g)
        {
            Image img = new Image();
            img.Width = TamanhoIcone;
            img.Height = TamanhoIcone;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

            ItemBarra it = NovoItem(g.Chave, LarguraApp, img, null);
            it.Etiqueta = () => TextoDaApp(it);
            it.Icone = img;
            it.Grupo = g;
            if (vidro.TemEfeito == false)
            {
                Border realce = new Border();
                realce.Margin = new Thickness(2, 4, 2, 4);
                realce.CornerRadius = new CornerRadius(11);
                realce.Background = Tema.PincelRealce;
                realce.Opacity = 0;
                it.Realce = realce;
                it.Visual.Children.Insert(0, realce);
            }

            // traco no fundo da barra: comprido na app em uso, um ponto nas outras abertas
            Rectangle traco = new Rectangle();
            traco.Height = 3;
            traco.RadiusX = 1.5;
            traco.RadiusY = 1.5;
            traco.Fill = Tema.PincelTexto;
            traco.VerticalAlignment = VerticalAlignment.Bottom;
            traco.HorizontalAlignment = HorizontalAlignment.Center;
            traco.Margin = new Thickness(0, 0, 0, 1);
            it.Traco = traco;
            it.Visual.Children.Add(traco);

            it.Clique = () => ClicarApp(it);
            it.CliqueMeio = () => AbrirNova(it);
            it.CliqueDireito = () => AbrirMenuDaApp(it);
            return it;
        }

        private static string TextoDaApp(ItemBarra it)
        {
            if (it.Grupo.Janelas.Count == 1 && string.IsNullOrWhiteSpace(it.Grupo.Janelas[0].Titulo) == false)
            {
                return it.Grupo.Janelas[0].Titulo;
            }
            else if (it.Grupo.Janelas.Count > 1)
            {
                return it.Grupo.Nome + " · " + it.Grupo.Janelas.Count + " janelas";
            }
            return it.Grupo.Nome;
        }

        private void MarcarAppAtiva()
        {
            foreach (ItemBarra it in itens)
            {
                if (it.EhApp == false)
                {
                    continue;
                }
                bool ativa = janelaDaFrente != IntPtr.Zero && it.Grupo.Janelas.Exists(j => j.Hwnd == janelaDaFrente);
                if (ativa == true || it.Grupo.Aberta == false)
                {
                    it.Atencao = false;
                }
                it.Traco.Fill = it.Atencao ? PincelAtencao : Tema.PincelTexto;
                it.LarguraTraco.Alvo = it.Grupo.Aberta == false ? 0 : (ativa || it.Atencao ? 17 : 5);
                it.Traco.Opacity = ativa || it.Atencao ? 1 : 0.7;
            }
            ComecarDesenho();
        }

        private void PedirAtencao(IntPtr janela)
        {
            ItemBarra it = itens.Find(i => i.EhApp == true && i.Grupo.Janelas.Exists(j => j.Hwnd == janela));
            if (it != null && janela != janelaDaFrente)
            {
                it.Atencao = true;
                MarcarAppAtiva();
            }
        }

        private void ClicarApp(ItemBarra it)
        {
            List<JanelaAberta> janelas = it.Grupo.Janelas;
            if (janelas.Count == 0)
            {
                AbrirNova(it);
            }
            else if (janelas.Count == 1)
            {
                IntPtr h = janelas[0].Hwnd;
                if (h == janelaDaFrente && Win32.IsIconic(h) == false)
                {
                    Win32.ShowWindow(h, Win32.SW_MINIMIZE);
                }
                else
                {
                    Acoes.Ativar(h);
                }
            }
            else
            {
                // varias janelas: escolher qual
                List<OpcaoMenu> opcoes = new List<OpcaoMenu>();
                foreach (JanelaAberta j in janelas)
                {
                    IntPtr h = j.Hwnd;
                    string titulo = string.IsNullOrWhiteSpace(j.Titulo) ? it.Grupo.Nome : j.Titulo;
                    opcoes.Add(new OpcaoMenu(h == janelaDaFrente ? Tema.IconeVisto : Tema.IconeJanela, titulo, () => Acoes.Ativar(h)));
                }
                AbrirMenu(it, opcoes);
            }
        }

        private static void AbrirNova(ItemBarra it)
        {
            if (it.Fixada != null && it.Fixada.Ligacao != null && File.Exists(it.Fixada.Ligacao) == true)
            {
                Acoes.Abrir(it.Fixada.Ligacao);
            }
            else
            {
                Acoes.Lancar(it.Grupo);
            }
        }

        private void AbrirMenuDaApp(ItemBarra it)
        {
            List<OpcaoMenu> opcoes = new List<OpcaoMenu>();
            GrupoApp g = it.Grupo;
            opcoes.Add(new OpcaoMenu(Tema.IconeAdicionar, g.Aberta ? "Nova janela" : "Abrir", () => AbrirNova(it)));
            if (it.Fixada != null)
            {
                opcoes.Add(new OpcaoMenu(Tema.IconeDesafixar, "Desafixar da barra", () =>
                {
                    Definicoes.Atual.AppsBarra.Remove(it.Fixada);
                    Definicoes.GuardarDepois();
                    AtualizarApps();
                }));
            }
            else
            {
                opcoes.Add(new OpcaoMenu(Tema.IconeFixar, "Fixar na barra", () =>
                {
                    AppFixada f = new AppFixada();
                    f.Chave = g.Chave;
                    f.Nome = g.Nome;
                    f.Caminho = g.Caminho;
                    f.Aumid = g.Aumid;
                    Definicoes.Atual.AppsBarra.Add(f);
                    Definicoes.GuardarDepois();
                    AtualizarApps();
                }));
            }
            if (g.Aberta == true)
            {
                int n = g.Janelas.Count;
                opcoes.Add(new OpcaoMenu(null, null, null));
                opcoes.Add(new OpcaoMenu(Tema.IconeFechar, n > 1 ? "Fechar as " + n + " janelas" : "Fechar a janela", () =>
                {
                    foreach (JanelaAberta j in g.Janelas)
                    {
                        Acoes.FecharJanela(j.Hwnd);
                    }
                }));
            }
            AbrirMenu(it, opcoes);
        }

        // Da primeira vez: as mesmas apps que estavam fixadas na barra do Windows.
        // (as apps da Store fixadas la nao tem atalho em ficheiro: essas fixam-se a mao)
        private static void CopiarAppsDoWindows()
        {
            Definicoes d = Definicoes.Atual;
            if (d.AppsBarraCopiadas == true)
            {
                return;
            }
            d.AppsBarraCopiadas = true;
            try
            {
                string pasta = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                if (Directory.Exists(pasta) == true)
                {
                    FileInfo[] atalhos = new DirectoryInfo(pasta).GetFiles("*.lnk");
                    // pela ordem em que foram fixadas
                    Array.Sort(atalhos, (a, b) => a.CreationTimeUtc.CompareTo(b.CreationTimeUtc));
                    foreach (FileInfo a in atalhos)
                    {
                        string programa;
                        string id;
                        Shell.LerAtalho(a.FullName, out programa, out id);
                        if (programa == null && id == null)
                        {
                            continue;
                        }
                        AppFixada f = new AppFixada();
                        f.Nome = System.IO.Path.GetFileNameWithoutExtension(a.Name);
                        f.Aumid = id;
                        f.Caminho = programa != null && File.Exists(programa) ? programa : null;
                        f.Chave = id ?? programa.ToLowerInvariant();
                        f.Ligacao = a.FullName;
                        if (d.AppsBarra.Exists(x => x.Chave.Equals(f.Chave, StringComparison.OrdinalIgnoreCase)) == false)
                        {
                            d.AppsBarra.Add(f);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Barra.CopiarAppsDoWindows");
            }
            Definicoes.GuardarDepois();
        }




        //Musica
        //------------------------------------------------------------------

        private void AtualizarMedia()
        {
            ControloMedia.PedirCapa(Definicoes.Atual.BarraMedia);
            bool ha = Definicoes.Atual.BarraMedia == true && ControloMedia.TemMedia == true;
            if (ha == true && itemMedia == null)
            {
                // capa com cantos redondos e, ao lado, o botao
                StackPanel sp = new StackPanel();
                sp.Orientation = Orientation.Horizontal;
                sp.HorizontalAlignment = HorizontalAlignment.Center;
                sp.VerticalAlignment = VerticalAlignment.Center;
                capa = new Border();
                capa.Width = 30;
                capa.Height = 30;
                capa.CornerRadius = new CornerRadius(7);
                glifoCapa = Glifo(Tema.IconeMusica, 14);
                capa.Child = glifoCapa;
                glifoPlay = Glifo("", 14);
                glifoPlay.Margin = new Thickness(11, 0, 3, 0);
                sp.Children.Add(capa);
                sp.Children.Add(glifoPlay);
                itemMedia = NovoItem("musica", 72, sp, () => TextoMusica());
                itemMedia.Clique = () => ControloMedia.PlayPausa();
                itemMedia.CliqueDireito = () => AbrirMenuMusica();
                itens.Insert(itens.IndexOf(separadorApps) + 1, itemMedia);
            }
            else if (ha == false && itemMedia != null)
            {
                itemMedia.ASair = true;
                itemMedia.Entrada.Alvo = 0;
                if (sobRato == itemMedia)
                {
                    MudarSobRato(null);
                }
                itemMedia = null;
            }
            if (itemMedia != null)
            {
                glifoPlay.Text = ControloMedia.ATocar ? Tema.IconePausa : Tema.IconePlay;
                if (ControloMedia.Capa != null)
                {
                    ImageBrush b = new ImageBrush(ControloMedia.Capa);
                    b.Stretch = Stretch.UniformToFill;
                    capa.Background = b;
                    glifoCapa.Visibility = Visibility.Collapsed;
                }
                else
                {
                    capa.Background = Tema.PincelRealce;
                    glifoCapa.Visibility = Visibility.Visible;
                }
                RefrescarEtiqueta();
            }
            ComecarDesenho();
        }

        private static string TextoMusica()
        {
            return string.IsNullOrWhiteSpace(ControloMedia.Artista) ? ControloMedia.Titulo : ControloMedia.Titulo + " – " + ControloMedia.Artista;
        }

        private void AbrirMenuMusica()
        {
            List<OpcaoMenu> opcoes = new List<OpcaoMenu>();
            opcoes.Add(new OpcaoMenu(ControloMedia.ATocar ? Tema.IconePausa : Tema.IconePlay, ControloMedia.ATocar ? "Pausa" : "Tocar", () => ControloMedia.PlayPausa()));
            opcoes.Add(new OpcaoMenu(Tema.IconeSeguinte, "Seguinte", () => ControloMedia.Seguinte()));
            opcoes.Add(new OpcaoMenu(Tema.IconeAnterior, "Anterior", () => ControloMedia.Anterior()));
            AbrirMenu(itemMedia, opcoes);
        }




        //Rede, volume, bateria e relogio
        //------------------------------------------------------------------

        private void AoMudarEstado()
        {
            if (itemSistema == null)
            {
                return;
            }
            glifoRede.Text = estado.GlifoRede;
            glifoVolume.Text = estado.GlifoVolume;
            glifoBateria.Text = estado.GlifoBateria;
            glifoBateria.Visibility = estado.TemBateria ? Visibility.Visible : Visibility.Collapsed;
            double largura = estado.TemBateria ? 98 : 70;
            if (itemSistema.Largura != largura)
            {
                itemSistema.Largura = largura;
                itemSistema.Visual.Width = largura;
                ComecarDesenho();
            }
            RefrescarEtiqueta();
        }

        private string EtiquetaSistema()
        {
            string t = estado.TextoRede + " · " + estado.TextoVolume;
            return estado.TemBateria ? t + " · " + estado.TextoBateria : t;
        }

        private void AbrirMenuSistema()
        {
            List<OpcaoMenu> opcoes = new List<OpcaoMenu>();
            opcoes.Add(new OpcaoMenu(estado.GlifoRede, "Definições de rede", () => Acoes.Abrir("ms-settings:network")));
            opcoes.Add(new OpcaoMenu(estado.GlifoVolume, "Definições de som", () => Acoes.Abrir("ms-settings:sound")));
            if (estado.TemBateria == true)
            {
                opcoes.Add(new OpcaoMenu(estado.GlifoBateria, "Definições de energia", () => Acoes.Abrir("ms-settings:powersleep")));
            }
            AbrirMenu(itemSistema, opcoes);
        }

        private void AtualizarRelogio()
        {
            DateTime agora = DateTime.Now;
            textoHora.Text = agora.ToString("HH:mm", CultureInfo.InvariantCulture);
            textoData.Text = agora.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            // acordar so quando o minuto mudar
            relogio.Stop();
            relogio.Interval = TimeSpan.FromMilliseconds(60000 - (agora.Second * 1000 + agora.Millisecond) + 30);
            relogio.Start();
        }

        // Windows 11: Win + N (notificacoes e calendario). Windows 10: Win + A (centro de acao)
        private static void AbrirNotificacoes()
        {
            bool onze = Environment.OSVersion.Version.Build >= 22000;
            Win32.PremirWinMais(onze ? Win32.VK_N : Win32.VK_A);
        }
    }
}
