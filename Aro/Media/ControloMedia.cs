using System;
using System.Threading.Tasks;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Aro.Media
{
    // Sabe o que esta a tocar no PC (Spotify, YouTube no navegador, etc.)
    // e deixa dar play / pausa / seguinte / anterior.
    // Usa a mesma API que o Windows usa para o controlo de media do volume.
    public static class ControloMedia
    {
        public static string Titulo = null;
        public static string Artista = null;
        public static bool ATocar = false;
        public static bool PodeAvancar = false;
        public static bool PodeRecuar = false;

        // Capa da musica. So se le quando a barra de tarefas a mostra (o anel nao precisa dela)
        public static ImageSource Capa = null;
        private static bool querCapa = false;

        // Avisa o anel que mudou alguma coisa (corre na thread da interface)
        public static event Action Mudou;

        private static GlobalSystemMediaTransportControlsSessionManager gestor;
        private static GlobalSystemMediaTransportControlsSession sessao;




        // Metodos:
        //------------------------------------------------------------------

        public static bool TemMedia
        {
            get { return sessao != null && string.IsNullOrWhiteSpace(Titulo) == false; }
        }

        public static async void Iniciar()
        {
            try
            {
                gestor = await Esperar(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                gestor.CurrentSessionChanged += (s, e) => NaInterface(() => LigarSessao(gestor.GetCurrentSession()));
                LigarSessao(gestor.GetCurrentSession());
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "ControloMedia.Iniciar");
            }
        }

        private static void LigarSessao(GlobalSystemMediaTransportControlsSession nova)
        {
            if (sessao != null)
            {
                sessao.MediaPropertiesChanged -= AoMudarPropriedades;
                sessao.PlaybackInfoChanged -= AoMudarReproducao;
            }
            sessao = nova;
            if (sessao == null)
            {
                Titulo = null;
                Artista = null;
                Capa = null;
                ATocar = false;
                Avisar();
                return;
            }
            // (o tempo da musica nao aparece em lado nenhum, e a capa so na barra de tarefas:
            //  nao os ler sem ser preciso poupa trabalho enquanto a musica toca)
            sessao.MediaPropertiesChanged += AoMudarPropriedades;
            sessao.PlaybackInfoChanged += AoMudarReproducao;
            LerPropriedades();
            LerReproducao();
        }

        private static void AoMudarPropriedades(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e)
        {
            NaInterface(() => LerPropriedades());
        }

        private static void AoMudarReproducao(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e)
        {
            NaInterface(() => LerReproducao());
        }

        private static async void LerPropriedades()
        {
            GlobalSystemMediaTransportControlsSession s = sessao;
            if (s == null)
            {
                return;
            }
            try
            {
                GlobalSystemMediaTransportControlsSessionMediaProperties p = await Esperar(s.TryGetMediaPropertiesAsync());
                if (s != sessao || p == null)
                {
                    return;
                }
                Titulo = p.Title;
                Artista = string.IsNullOrWhiteSpace(p.Artist) ? p.AlbumTitle : p.Artist;
                Avisar();
                if (querCapa == true)
                {
                    ImageSource nova = await LerCapa(p.Thumbnail);
                    if (s == sessao && Titulo == p.Title)
                    {
                        Capa = nova;
                        Avisar();
                    }
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "ControloMedia.LerPropriedades");
            }
        }

        // A barra de tarefas diz se quer a capa ou nao
        public static void PedirCapa(bool quer)
        {
            if (querCapa == quer)
            {
                return;
            }
            querCapa = quer;
            Capa = null;
            if (quer == true && sessao != null)
            {
                LerPropriedades();
            }
        }

        // Le a imagem da capa, ja pequena (na barra aparece com uns 30 pontos)
        private static async Task<ImageSource> LerCapa(IRandomAccessStreamReference referencia)
        {
            if (referencia == null)
            {
                return null;
            }
            try
            {
                IRandomAccessStreamWithContentType origem = await Esperar(referencia.OpenReadAsync());
                uint tamanho = (uint)Math.Min(origem.Size, 8UL * 1024 * 1024);
                if (tamanho == 0)
                {
                    return null;
                }
                DataReader leitor = new DataReader(origem.GetInputStreamAt(0));
                uint lidos = await Esperar(leitor.LoadAsync(tamanho));
                byte[] bytes = new byte[lidos];
                leitor.ReadBytes(bytes);

                BitmapImage img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.DecodePixelHeight = 96;
                img.StreamSource = new MemoryStream(bytes);
                img.EndInit();
                img.Freeze();
                return img;
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "ControloMedia.LerCapa");
                return null;
            }
        }

        private static void LerReproducao()
        {
            try
            {
                if (sessao == null)
                {
                    return;
                }
                GlobalSystemMediaTransportControlsSessionPlaybackInfo info = sessao.GetPlaybackInfo();
                if (info == null)
                {
                    // a sessao esta a fechar (ex.: fechaste o separador do video)
                    return;
                }
                ATocar = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                PodeAvancar = info.Controls != null && info.Controls.IsNextEnabled;
                PodeRecuar = info.Controls != null && info.Controls.IsPreviousEnabled;
                Avisar();
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "ControloMedia.LerReproducao");
            }
        }

        public static async void PlayPausa()
        {
            try
            {
                if (sessao != null)
                {
                    await Esperar(sessao.TryTogglePlayPauseAsync());
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "PlayPausa");
            }
        }

        public static async void Seguinte()
        {
            try
            {
                if (sessao != null)
                {
                    await Esperar(sessao.TrySkipNextAsync());
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Seguinte");
            }
        }

        public static async void Anterior()
        {
            try
            {
                if (sessao != null)
                {
                    await Esperar(sessao.TrySkipPreviousAsync());
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Anterior");
            }
        }

        private static void Avisar()
        {
            if (Mudou != null)
            {
                Mudou();
            }
        }

        // Espera que uma operacao do Windows acabe (e devolve o resultado).
        // Feito a mao para o Aro.exe nao precisar de nenhuma DLL extra ao lado.
        private static Task<T> Esperar<T>(IAsyncOperation<T> operacao)
        {
            TaskCompletionSource<T> fim = new TaskCompletionSource<T>();
            operacao.Completed = (info, estado) =>
            {
                try
                {
                    if (estado == AsyncStatus.Completed)
                    {
                        fim.TrySetResult(info.GetResults());
                    }
                    else if (estado == AsyncStatus.Canceled)
                    {
                        fim.TrySetCanceled();
                    }
                    else
                    {
                        fim.TrySetException(info.ErrorCode ?? new Exception("A operacao do Windows falhou"));
                    }
                }
                catch (Exception ex)
                {
                    fim.TrySetException(ex);
                }
            };
            return fim.Task;
        }

        private static void NaInterface(Action a)
        {
            Application app = Application.Current;
            if (app == null)
            {
                return;
            }
            app.Dispatcher.BeginInvoke(a);
        }
    }
}
