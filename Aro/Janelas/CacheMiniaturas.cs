using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Aro.Nativo;

namespace Aro.Janelas
{
    // Guarda uma "fotografia" de cada janela para as pre-visualizacoes das janelas minimizadas,
    // e vai carregando os icones das apps que usas (para o anel abrir sem esperar por eles).
    //
    // Porque? O Windows nem sempre desenha as janelas minimizadas, por isso a pre-visualizacao
    // ao vivo (DWM) pode ficar vazia. Entao tiramos fotografias enquanto as janelas estao visiveis.
    //
    // Quando tiramos fotografias (so nestes momentos, nada a correr de tempos a tempos):
    //  - quando sais de uma janela (outra janela vem para a frente)
    //  - pouco depois de uma janela vir para a frente
    //  - quando uma janela comeca a ser minimizada
    //  - quando o Aro abre, todas as janelas visiveis
    // As fotografias sao tiradas numa thread a parte (PrintWindow), pequenas e guardadas
    // em JPEG (ocupam ~10x menos memoria).
    public static class CacheMiniaturas
    {
        private const int LarguraMaxima = 400;
        private const int MaximoFotos = 80;

        private static ConcurrentDictionary<IntPtr, byte[]> fotos = new ConcurrentDictionary<IntPtr, byte[]>();
        private static BlockingCollection<IntPtr> fila = new BlockingCollection<IntPtr>();
        private static ConcurrentDictionary<IntPtr, byte> naFila = new ConcurrentDictionary<IntPtr, byte>();
        private static Win32.WinEventDelegate procEventos;   // guardado para o GC nao o apagar
        private static IntPtr ganchoFrente = IntPtr.Zero;
        private static IntPtr ganchoMinimizar = IntPtr.Zero;
        private static IntPtr janelaDaFrente = IntPtr.Zero;
        private static DispatcherTimer esperaNova;
        private static IntPtr novaDaFrente = IntPtr.Zero;
        private static readonly uint meuPid = Util.IdProcesso;

        // A ultima janela de app que esteve a frente (para devolver o foco quando o anel
        // foi aberto pela bandeja e uma ferramenta precisa de uma app com foco)
        public static IntPtr UltimaJanelaApp = IntPtr.Zero;




        // Metodos:
        //------------------------------------------------------------------

        public static void Iniciar()
        {
            Thread trabalhador = new Thread(Trabalhar);
            trabalhador.IsBackground = true;
            trabalhador.Priority = ThreadPriority.BelowNormal;
            trabalhador.Name = "Aro - fotografias";
            // STA: os icones da Shell funcionam melhor assim
            trabalhador.SetApartmentState(ApartmentState.STA);
            trabalhador.Start();

            procEventos = AoEvento;
            ganchoFrente = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero,
                procEventos, 0, 0, Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);
            ganchoMinimizar = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_MINIMIZESTART, Win32.EVENT_SYSTEM_MINIMIZESTART, IntPtr.Zero,
                procEventos, 0, 0, Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);

            janelaDaFrente = Win32.GetForegroundWindow();
            if (ListaJanelas.EhJanelaDeApp(janelaDaFrente) == true)
            {
                UltimaJanelaApp = janelaDaFrente;
            }

            // um so temporizador, reutilizado (antes: um novo a cada mudanca de janela)
            esperaNova = new DispatcherTimer();
            esperaNova.Interval = TimeSpan.FromMilliseconds(700);
            esperaNova.Tick += (o, e) =>
            {
                esperaNova.Stop();
                Pedir(novaDaFrente);
            };

            // fotografias iniciais de todas as janelas visiveis
            foreach (GrupoApp g in ListaJanelas.ObterGrupos())
            {
                foreach (JanelaAberta j in g.Janelas)
                {
                    Pedir(j.Hwnd);
                }
            }
        }

        public static void Parar()
        {
            if (ganchoFrente != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(ganchoFrente);
            }
            if (ganchoMinimizar != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(ganchoMinimizar);
            }
            if (esperaNova != null)
            {
                esperaNova.Stop();
            }
        }

        // Ultima fotografia de uma janela (ou null)
        public static BitmapSource Obter(IntPtr hwnd)
        {
            byte[] jpeg;
            if (fotos.TryGetValue(hwnd, out jpeg) == false)
            {
                return null;
            }
            try
            {
                BitmapImage img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.StreamSource = new MemoryStream(jpeg);
                img.EndInit();
                img.Freeze();
                return img;
            }
            catch
            {
                return null;
            }
        }

        // Tira as fotografias das janelas que ja fecharam
        public static void Limpar()
        {
            foreach (IntPtr h in new List<IntPtr>(fotos.Keys))
            {
                if (Win32.IsWindow(h) == false)
                {
                    byte[] lixo;
                    fotos.TryRemove(h, out lixo);
                }
            }
        }

        private static void AoEvento(IntPtr gancho, uint tipo, IntPtr hwnd, int idObjeto, int idFilho, uint thread, uint tempo)
        {
            if (idObjeto != 0 || hwnd == IntPtr.Zero)
            {
                return;
            }
            if (tipo == Win32.EVENT_SYSTEM_FOREGROUND)
            {
                // a janela de onde saiste ainda esta visivel: boa altura para a fotografar
                Pedir(janelaDaFrente);
                janelaDaFrente = hwnd;
                if (ListaJanelas.EhJanelaDeApp(hwnd) == true)
                {
                    UltimaJanelaApp = hwnd;
                }
                // e a nova, quando ja tiver acabado de se desenhar
                novaDaFrente = hwnd;
                esperaNova.Stop();
                esperaNova.Start();
            }
            else if (tipo == Win32.EVENT_SYSTEM_MINIMIZESTART)
            {
                Pedir(hwnd);
            }
        }

        private static void Pedir(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || Win32.IsWindow(hwnd) == false || Win32.IsWindowVisible(hwnd) == false)
            {
                return;
            }
            uint pid;
            Win32.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == meuPid)
            {
                return;
            }
            if (naFila.TryAdd(hwnd, 0) == true)
            {
                fila.Add(hwnd);
            }
        }

        private static void Trabalhar()
        {
            foreach (IntPtr hwnd in fila.GetConsumingEnumerable())
            {
                byte lixo;
                naFila.TryRemove(hwnd, out lixo);
                try
                {
                    if (Win32.IsWindow(hwnd) == false)
                    {
                        continue;
                    }

                    // ir carregando o icone da app (o anel depois abre sem esperar por ele)
                    GrupoApp g = ListaJanelas.GrupoDaJanela(hwnd);
                    if (g == null)
                    {
                        // nao e uma janela que o anel mostre: nao vale a pena fotografar
                        continue;
                    }
                    if (Icones.JaCarregado(g) == null)
                    {
                        Icones.DoGrupo(g);
                    }

                    // minimizada = nao ha nada para fotografar (fica a fotografia antiga)
                    if (Win32.IsIconic(hwnd) == true)
                    {
                        continue;
                    }
                    byte[] foto = Fotografar(hwnd);
                    if (foto != null)
                    {
                        if (fotos.Count >= MaximoFotos && fotos.ContainsKey(hwnd) == false)
                        {
                            Limpar();
                        }
                        fotos[hwnd] = foto;
                    }
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "CacheMiniaturas");
                }
                finally
                {
                    // acabou o que havia para fotografar: daqui a pouco devolver a memoria ao Windows
                    if (fila.Count == 0)
                    {
                        Application app = Application.Current;
                        if (app != null)
                        {
                            app.Dispatcher.BeginInvoke(new Action(App.AgendarDevolverMemoria));
                        }
                    }
                }
            }
        }

        // Pede a janela para se desenhar num bitmap (funciona mesmo se estiver tapada)
        // e devolve a fotografia pequena em JPEG
        private static byte[] Fotografar(IntPtr hwnd)
        {
            Win32.RECT janela;
            if (Win32.GetWindowRect(hwnd, out janela) == false)
            {
                return null;
            }
            int w = janela.Largura;
            int h = janela.Altura;
            if (w < 40 || h < 40 || w > 10000 || h > 10000)
            {
                return null;
            }

            // a parte visivel da janela (sem as bordas invisiveis do Windows 10/11)
            Win32.RECT visivel;
            int ox = 0, oy = 0, vw = w, vh = h;
            if (Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_EXTENDED_FRAME_BOUNDS, out visivel, Marshal.SizeOf(typeof(Win32.RECT))) == 0)
            {
                ox = Math.Max(0, visivel.Left - janela.Left);
                oy = Math.Max(0, visivel.Top - janela.Top);
                vw = Math.Min(w - ox, visivel.Largura);
                vh = Math.Min(h - oy, visivel.Altura);
                if (vw < 20 || vh < 20)
                {
                    ox = 0; oy = 0; vw = w; vh = h;
                }
            }

            IntPtr dcEcra = Win32.GetDC(IntPtr.Zero);
            IntPtr dcGrande = Win32.CreateCompatibleDC(dcEcra);
            IntPtr dcPequeno = Win32.CreateCompatibleDC(dcEcra);
            IntPtr bitsGrande, bitsPequeno;
            Win32.BITMAPINFOHEADER infoGrande = Cabecalho(w, h);
            IntPtr bmpGrande = Win32.CreateDIBSection(dcEcra, ref infoGrande, Win32.DIB_RGB_COLORS, out bitsGrande, IntPtr.Zero, 0);
            int pw = Math.Min(LarguraMaxima, vw);
            int ph = Math.Max(1, (int)Math.Round(vh * (pw / (double)vw)));
            Win32.BITMAPINFOHEADER infoPequeno = Cabecalho(pw, ph);
            IntPtr bmpPequeno = Win32.CreateDIBSection(dcEcra, ref infoPequeno, Win32.DIB_RGB_COLORS, out bitsPequeno, IntPtr.Zero, 0);
            IntPtr antigoGrande = Win32.SelectObject(dcGrande, bmpGrande);
            IntPtr antigoPequeno = Win32.SelectObject(dcPequeno, bmpPequeno);
            try
            {
                if (Win32.PrintWindow(hwnd, dcGrande, Win32.PW_RENDERFULLCONTENT) == false)
                {
                    return null;
                }
                Win32.SetStretchBltMode(dcPequeno, Win32.HALFTONE);
                Win32.SetBrushOrgEx(dcPequeno, 0, 0, IntPtr.Zero);
                Win32.StretchBlt(dcPequeno, 0, 0, pw, ph, dcGrande, ox, oy, vw, vh, Win32.SRCCOPY);

                byte[] px = new byte[pw * ph * 4];
                Marshal.Copy(bitsPequeno, px, 0, px.Length);

                // fotografia toda preta = a janela nao se deixou fotografar: ignorar
                long soma = 0;
                for (int i = 0; i < px.Length; i += 16)
                {
                    soma += px[i] + px[i + 1] + px[i + 2];
                }
                if (soma / Math.Max(1, px.Length / 16) < 6)
                {
                    return null;
                }

                BitmapSource b = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgr32, null, px, pw * 4);
                JpegBitmapEncoder jpeg = new JpegBitmapEncoder();
                jpeg.QualityLevel = 82;
                jpeg.Frames.Add(BitmapFrame.Create(b));
                using (MemoryStream m = new MemoryStream())
                {
                    jpeg.Save(m);
                    return m.ToArray();
                }
            }
            finally
            {
                Win32.SelectObject(dcGrande, antigoGrande);
                Win32.SelectObject(dcPequeno, antigoPequeno);
                Win32.DeleteObject(bmpGrande);
                Win32.DeleteObject(bmpPequeno);
                Win32.DeleteDC(dcGrande);
                Win32.DeleteDC(dcPequeno);
                Win32.ReleaseDC(IntPtr.Zero, dcEcra);
            }
        }

        private static Win32.BITMAPINFOHEADER Cabecalho(int w, int h)
        {
            Win32.BITMAPINFOHEADER info = new Win32.BITMAPINFOHEADER();
            info.biSize = (uint)Marshal.SizeOf(typeof(Win32.BITMAPINFOHEADER));
            info.biWidth = w;
            info.biHeight = -h;
            info.biPlanes = 1;
            info.biBitCount = 32;
            return info;
        }
    }
}
