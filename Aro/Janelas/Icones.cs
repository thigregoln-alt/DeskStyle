using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aro.Nativo;

namespace Aro.Janelas
{
    // Icones das apps em boa qualidade (grandes), com cache.
    // Ordem de tentativa:
    //  1. App da Store -> icone da pasta de apps do Windows (shell:AppsFolder\ID)
    //  2. .exe antigo   -> o maior icone que o .exe tem, aumentado "ao pixel" (fica nitido)
    //  3. .exe          -> icone do ficheiro, em tamanho grande
    //  4. ultimo recurso -> icone da propria janela
    public static class Icones
    {
        private const int TamanhoPixeis = 96;
        private static ConcurrentDictionary<string, ImageSource> cache = new ConcurrentDictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);




        // Metodos:
        //------------------------------------------------------------------

        // So o que ja esta guardado (nao carrega nada: para o anel abrir sem esperar)
        public static ImageSource JaCarregado(GrupoApp g)
        {
            ImageSource icone;
            if (g.Chave != null && cache.TryGetValue(g.Chave, out icone) == true)
            {
                return icone;
            }
            return null;
        }

        // Carrega os icones noutra thread; "pronto" corre na thread da janela, um grupo de cada vez
        public static void CarregarEmFundo(List<GrupoApp> grupos, Action<GrupoApp> pronto)
        {
            System.Windows.Threading.Dispatcher despachante = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            System.Threading.Thread t = new System.Threading.Thread(() =>
            {
                foreach (GrupoApp g in grupos)
                {
                    try
                    {
                        ImageSource icone = DoGrupo(g);
                        if (icone != null)
                        {
                            despachante.BeginInvoke(new Action(() =>
                            {
                                g.Icone = icone;
                                pronto(g);
                            }));
                        }
                    }
                    catch (Exception ex)
                    {
                        Registo.Erro(ex, "Icones.CarregarEmFundo");
                    }
                }
            });
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        public static ImageSource DoGrupo(GrupoApp g)
        {
            ImageSource icone;
            if (cache.TryGetValue(g.Chave, out icone) == true)
            {
                return icone;
            }

            icone = null;
            if (g.Aumid != null && ListaJanelas.EhAppDaStore(g.Caminho))
            {
                icone = DaShell("shell:AppsFolder\\" + g.Aumid);
            }
            if (icone == null && g.Caminho != null)
            {
                // so devolve alguma coisa se o .exe so tiver icones pequenos
                icone = DoExeAntigo(g.Caminho);
            }
            if (icone == null && g.Caminho != null)
            {
                icone = DaShell(g.Caminho);
            }
            if (icone == null && g.Aumid != null)
            {
                icone = DaShell("shell:AppsFolder\\" + g.Aumid);
            }
            if (icone == null && g.Janelas.Count > 0)
            {
                icone = DaJanela(g.Janelas[0].Hwnd);
            }

            if (icone != null)
            {
                cache[g.Chave] = icone;
            }
            return icone;
        }

        // Icone de uma app da lista de pesquisa (nome "de analise" da pasta de apps)
        public static ImageSource DaPastaDeApps(string analise)
        {
            string chave = "apps:" + analise;
            ImageSource icone;
            if (cache.TryGetValue(chave, out icone) == true)
            {
                return icone;
            }
            icone = DaShell("shell:AppsFolder\\" + analise);
            if (icone != null)
            {
                // a pesquisa pode mostrar centenas de apps: nao guardar icones para sempre
                if (cache.Count > 400)
                {
                    foreach (string k in new List<string>(cache.Keys))
                    {
                        if (k.StartsWith("apps:", StringComparison.Ordinal))
                        {
                            ImageSource lixo;
                            cache.TryRemove(k, out lixo);
                        }
                    }
                }
                cache[chave] = icone;
            }
            return icone;
        }

        public static ImageSource DaShell(string caminho)
        {
            IShellItem item = null;
            IntPtr hbmp = IntPtr.Zero;
            try
            {
                if (Shell.SHCreateItemFromParsingName(caminho, IntPtr.Zero, Shell.IID_IShellItem, out item) != 0 || item == null)
                {
                    return null;
                }
                IShellItemImageFactory fabrica = item as IShellItemImageFactory;
                if (fabrica == null)
                {
                    return null;
                }
                Win32.SIZE tamanho = new Win32.SIZE();
                tamanho.cx = TamanhoPixeis;
                tamanho.cy = TamanhoPixeis;
                if (fabrica.GetImage(tamanho, Shell.SIIGBF_ICONONLY | Shell.SIIGBF_BIGGERSIZEOK, out hbmp) != 0 || hbmp == IntPtr.Zero)
                {
                    return null;
                }
                return DeHBitmap(hbmp);
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Icones.DaShell(" + caminho + ")");
                return null;
            }
            finally
            {
                if (hbmp != IntPtr.Zero)
                {
                    Win32.DeleteObject(hbmp);
                }
                if (item != null)
                {
                    Marshal.ReleaseComObject(item);
                }
            }
        }

        // Apps antigas (ex.: Dev-C++) so tem icones pequenos (32 ou 48 pixeis).
        // O Windows aumentava-os para o tamanho do anel: ficavam desfocados e com um
        // quadrado a volta. Aqui le-se o maior icone que esta dentro do .exe e
        // cada pixel vira um quadrado de 2x2 ou 3x3 (fica nitido, como pixel art).
        // Devolve null se o .exe tiver um icone grande (128 ou mais): esse fica perfeito pela Shell.
        private static ImageSource DoExeAntigo(string caminho)
        {
            if (caminho.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == false)
            {
                return null;
            }
            IntPtr modulo = IntPtr.Zero;
            IntPtr hicon = IntPtr.Zero;
            try
            {
                modulo = Win32.LoadLibraryEx(caminho, IntPtr.Zero, Win32.LOAD_LIBRARY_AS_DATAFILE | Win32.LOAD_LIBRARY_AS_IMAGE_RESOURCE);
                if (modulo == IntPtr.Zero)
                {
                    return null;
                }

                // 1) o primeiro grupo de icones do .exe (e o que o Windows mostra)
                IntPtr numeroGrupo = IntPtr.Zero;
                string nomeGrupo = null;
                Win32.EnumResourceNames(modulo, Win32.RT_GROUP_ICON, (m, tipo, nome, p) =>
                {
                    if (((ulong)nome.ToInt64() >> 16) == 0)
                    {
                        numeroGrupo = nome;
                    }
                    else
                    {
                        nomeGrupo = Marshal.PtrToStringUni(nome);
                    }
                    return false; // so o primeiro
                }, IntPtr.Zero);
                IntPtr infoGrupo;
                if (nomeGrupo != null)
                {
                    infoGrupo = Win32.FindResource(modulo, nomeGrupo, Win32.RT_GROUP_ICON);
                }
                else if (numeroGrupo != IntPtr.Zero)
                {
                    infoGrupo = Win32.FindResource(modulo, numeroGrupo, Win32.RT_GROUP_ICON);
                }
                else
                {
                    return null;
                }
                byte[] grupo = LerRecurso(modulo, infoGrupo);
                if (grupo == null || grupo.Length < 6)
                {
                    return null;
                }

                // 2) a lista de tamanhos: 6 bytes de cabecalho + 14 bytes por tamanho
                //    (largura, altura, cores, -, planos, bits, tamanho, numero do icone)
                int quantos = BitConverter.ToUInt16(grupo, 4);
                int melhor = -1;
                int melhorLargura = 0;
                int melhorBits = 0;
                for (int i = 0; i < quantos && 6 + i * 14 + 14 <= grupo.Length; i++)
                {
                    int o = 6 + i * 14;
                    int largura = grupo[o] == 0 ? 256 : grupo[o];
                    int bits = BitConverter.ToUInt16(grupo, o + 6);
                    if (largura > melhorLargura || (largura == melhorLargura && bits > melhorBits))
                    {
                        melhor = i;
                        melhorLargura = largura;
                        melhorBits = bits;
                    }
                }
                if (melhor < 0 || melhorLargura >= 128)
                {
                    return null;
                }
                int om = 6 + melhor * 14;
                int altura = grupo[om + 1] == 0 ? 256 : grupo[om + 1];
                int numeroIcone = BitConverter.ToUInt16(grupo, om + 12);

                // 3) o icone em si, no tamanho original
                byte[] dados = LerRecurso(modulo, Win32.FindResource(modulo, new IntPtr(numeroIcone), Win32.RT_ICON));
                if (dados == null)
                {
                    return null;
                }
                hicon = Win32.CreateIconFromResourceEx(dados, (uint)dados.Length, true, 0x00030000, melhorLargura, altura, 0);
                if (hicon == IntPtr.Zero)
                {
                    return null;
                }
                BitmapSource b = Imaging.CreateBitmapSourceFromHIcon(hicon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                return AumentarAoPixel(b);
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Icones.DoExeAntigo(" + caminho + ")");
                return null;
            }
            finally
            {
                if (hicon != IntPtr.Zero)
                {
                    Win32.DestroyIcon(hicon);
                }
                if (modulo != IntPtr.Zero)
                {
                    Win32.FreeLibrary(modulo);
                }
            }
        }

        private static byte[] LerRecurso(IntPtr modulo, IntPtr info)
        {
            if (info == IntPtr.Zero)
            {
                return null;
            }
            uint tamanho = Win32.SizeofResource(modulo, info);
            IntPtr ponteiro = Win32.LockResource(Win32.LoadResource(modulo, info));
            if (ponteiro == IntPtr.Zero || tamanho == 0)
            {
                return null;
            }
            byte[] dados = new byte[tamanho];
            Marshal.Copy(ponteiro, dados, 0, (int)tamanho);
            return dados;
        }

        // Cada pixel vira um quadrado de k x k, ate a imagem ter pelo menos TamanhoPixeis
        // (32 -> 96, 48 -> 96). Assim fica nitida em vez de desfocada.
        private static BitmapSource AumentarAoPixel(BitmapSource b)
        {
            FormatConvertedBitmap c = new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0);
            int w = c.PixelWidth;
            int h = c.PixelHeight;
            int maior = Math.Max(w, h);
            int k = Math.Max(1, (TamanhoPixeis + maior - 1) / maior);
            byte[] px = new byte[w * h * 4];
            c.CopyPixels(px, w * 4, 0);

            int W = w * k;
            int H = h * k;
            byte[] grande = new byte[W * H * 4];
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    Buffer.BlockCopy(px, ((y / k) * w + x / k) * 4, grande, (y * W + x) * 4, 4);
                }
            }
            BitmapSource r = BitmapSource.Create(W, H, 96, 96, PixelFormats.Pbgra32, null, grande, W * 4);
            r.Freeze();
            return r;
        }

        public static ImageSource DaJanela(IntPtr hwnd)
        {
            try
            {
                IntPtr icone;
                Win32.SendMessageTimeout(hwnd, Win32.WM_GETICON, new IntPtr(Win32.ICON_BIG), IntPtr.Zero, 0x0002, 100, out icone);
                if (icone == IntPtr.Zero)
                {
                    icone = Win32.GetClassLongPtr(hwnd, Win32.GCLP_HICON);
                }
                if (icone == IntPtr.Zero)
                {
                    return null;
                }
                BitmapSource b = Imaging.CreateBitmapSourceFromHIcon(icone, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                b.Freeze();
                return b;
            }
            catch
            {
                return null;
            }
        }

        // HBITMAP (32 bits com transparencia) -> imagem do WPF
        private static BitmapSource DeHBitmap(IntPtr hbmp)
        {
            Win32.BITMAP bm;
            Win32.GetObject(hbmp, Marshal.SizeOf(typeof(Win32.BITMAP)), out bm);
            int w = bm.bmWidth;
            int h = Math.Abs(bm.bmHeight);
            if (w <= 0 || h <= 0)
            {
                return null;
            }

            Win32.BITMAPINFOHEADER info = new Win32.BITMAPINFOHEADER();
            info.biSize = (uint)Marshal.SizeOf(typeof(Win32.BITMAPINFOHEADER));
            info.biWidth = w;
            info.biHeight = -h;
            info.biPlanes = 1;
            info.biBitCount = 32;
            byte[] px = new byte[w * h * 4];
            IntPtr dc = Win32.GetDC(IntPtr.Zero);
            Win32.GetDIBits(dc, hbmp, 0, (uint)h, px, ref info, Win32.DIB_RGB_COLORS);
            Win32.ReleaseDC(IntPtr.Zero, dc);

            // Ver se tem transparencia e se as cores ja vem multiplicadas pelo alfa
            bool temAlfa = false;
            bool preMultiplicado = true;
            for (int i = 0; i < px.Length; i += 4)
            {
                byte a = px[i + 3];
                if (a != 0)
                {
                    temAlfa = true;
                }
                if (px[i] > a || px[i + 1] > a || px[i + 2] > a)
                {
                    preMultiplicado = false;
                }
            }
            if (temAlfa == false)
            {
                for (int i = 3; i < px.Length; i += 4)
                {
                    px[i] = 255;
                }
                preMultiplicado = true;
            }

            PixelFormat formato = preMultiplicado ? PixelFormats.Pbgra32 : PixelFormats.Bgra32;
            BitmapSource b = BitmapSource.Create(w, h, 96, 96, formato, null, px, w * 4);
            b.Freeze();
            return b;
        }

        // Carregar icones em segundo plano quando o programa abre (o primeiro anel fica mais rapido)
        public static void Aquecer()
        {
            System.Threading.Thread t = new System.Threading.Thread(() =>
            {
                try
                {
                    foreach (GrupoApp g in ListaJanelas.ObterGrupos())
                    {
                        DoGrupo(g);
                    }
                    foreach (AppFixada a in Definicoes.Atual.AppsFixadas.ToArray())
                    {
                        GrupoApp g = new GrupoApp();
                        g.Chave = a.Chave;
                        g.Caminho = a.Caminho;
                        g.Aumid = a.Aumid;
                        DoGrupo(g);
                    }
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "Icones.Aquecer");
                }
            });
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }
    }
}
