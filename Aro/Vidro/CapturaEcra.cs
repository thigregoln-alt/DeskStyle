using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aro.Nativo;

namespace Aro.Vidro
{
    // Tira uma "foto" do monitor antes do anel aparecer.
    // A foto serve de fundo da janela do anel (parece transparente)
    // e e a imagem que o vidro mostra por tras.
    //
    // Pode correr noutra thread (as imagens ficam "congeladas" e servem em qualquer thread).
    public class CapturaEcra
    {
        public BitmapSource Nitida;      // tamanho real, para o fundo e para a lente limpa
        public BitmapSource Desfocada;   // pequena e desfocada, para o vidro fosco
        public int Largura;
        public int Altura;

        // pixeis do ecra so para o conta-gotas (so se criam quando e preciso)
        private byte[] pixeis;




        // Metodos:
        //------------------------------------------------------------------

        // monitor = retangulo do monitor em pixeis; desfoque em pixeis reais
        public static CapturaEcra Capturar(Win32.RECT monitor, double desfoquePixeis)
        {
            CapturaEcra c = new CapturaEcra();
            int w = monitor.Largura;
            int h = monitor.Altura;
            c.Largura = w;
            c.Altura = h;

            IntPtr dcEcra = Win32.GetDC(IntPtr.Zero);
            IntPtr dcMemoria = Win32.CreateCompatibleDC(dcEcra);
            IntPtr bits;
            Win32.BITMAPINFOHEADER info = Cabecalho(w, h);
            IntPtr bmp = Win32.CreateDIBSection(dcEcra, ref info, Win32.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
            IntPtr antigo = Win32.SelectObject(dcMemoria, bmp);

            try
            {
                Win32.BitBlt(dcMemoria, 0, 0, w, h, dcEcra, monitor.Left, monitor.Top, Win32.SRCCOPY | Win32.CAPTUREBLT);

                // a imagem do WPF copia os pixeis diretamente do bitmap do Windows (sem copias pelo meio)
                c.Nitida = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, bits, w * h * 4, w * 4);
                c.Nitida.Freeze();

                if (desfoquePixeis < 1)
                {
                    c.Desfocada = c.Nitida;
                }
                else
                {
                    // Reduzir (2x ou 4x) e so depois desfocar: muito mais rapido e fica igual,
                    // porque uma imagem desfocada nao tem detalhes pequenos para perder.
                    int fator = desfoquePixeis < 4 ? 2 : 4;
                    int pw = Math.Max(1, w / fator);
                    int ph = Math.Max(1, h / fator);
                    byte[] pequeno = new byte[pw * ph * 4];
                    Reduzir(bits, w, fator, pequeno, pw, ph);

                    int raio = Math.Max(1, (int)Math.Round(desfoquePixeis / fator));
                    byte[] temp = new byte[pequeno.Length];
                    // 3 passagens de desfoque em caixa = quase igual a um desfoque gaussiano
                    for (int i = 0; i < 3; i++)
                    {
                        DesfocarCaixa(pequeno, temp, pw, ph, raio);
                    }
                    c.Desfocada = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgr32, null, pequeno, pw * 4);
                    c.Desfocada.Freeze();
                }
            }
            finally
            {
                Win32.SelectObject(dcMemoria, antigo);
                Win32.DeleteObject(bmp);
                Win32.DeleteDC(dcMemoria);
                Win32.ReleaseDC(IntPtr.Zero, dcEcra);
            }
            return c;
        }

        // Cor de um pixel do ecra (x, y em pixeis do monitor)
        public Color CorEm(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Largura || y >= Altura || Nitida == null)
            {
                return Colors.Black;
            }
            if (pixeis == null)
            {
                // so o conta-gotas usa isto: copiar o ecra todo uma vez
                pixeis = new byte[Largura * Altura * 4];
                Nitida.CopyPixels(pixeis, Largura * 4, 0);
            }
            int i = (y * Largura + x) * 4;
            return Color.FromRgb(pixeis[i + 2], pixeis[i + 1], pixeis[i]);
        }

        // Versao desfocada de uma imagem qualquer (usada na pre-visualizacao das definicoes)
        public static BitmapSource Desfocar(BitmapSource origem, double raioPixeis)
        {
            if (raioPixeis < 1)
            {
                return origem;
            }
            // reduzir (mais rapido) e desfocar 3 vezes
            double fator = raioPixeis < 4 ? 2 : 4;
            BitmapSource pequena = new TransformedBitmap(origem, new ScaleTransform(1 / fator, 1 / fator));
            FormatConvertedBitmap bgr = new FormatConvertedBitmap(pequena, PixelFormats.Bgr32, null, 0);
            int w = bgr.PixelWidth;
            int h = bgr.PixelHeight;
            byte[] px = new byte[w * h * 4];
            bgr.CopyPixels(px, w * 4, 0);
            byte[] temp = new byte[px.Length];
            int raio = Math.Max(1, (int)Math.Round(raioPixeis / fator));
            for (int i = 0; i < 3; i++)
            {
                DesfocarCaixa(px, temp, w, h, raio);
            }
            BitmapSource b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
            b.Freeze();
            return b;
        }

        public static Win32.BITMAPINFOHEADER Cabecalho(int w, int h)
        {
            Win32.BITMAPINFOHEADER info = new Win32.BITMAPINFOHEADER();
            info.biSize = (uint)Marshal.SizeOf(typeof(Win32.BITMAPINFOHEADER));
            info.biWidth = w;
            info.biHeight = -h; // negativo = linhas de cima para baixo
            info.biPlanes = 1;
            info.biBitCount = 32;
            info.biCompression = 0;
            return info;
        }

        // Reduz a imagem "fator" vezes: cada pixel novo e a media de um quadrado fator x fator
        // (w = largura de uma linha da origem, em pixeis)
        public static unsafe void Reduzir(IntPtr origem, int w, int fator, byte[] destino, int pw, int ph)
        {
            byte* src = (byte*)origem;
            int area = fator * fator;
            fixed (byte* dst = destino)
            {
                for (int y = 0; y < ph; y++)
                {
                    byte* linha = dst + (long)y * pw * 4;
                    for (int x = 0; x < pw; x++)
                    {
                        int b = 0, g = 0, r = 0;
                        for (int dy = 0; dy < fator; dy++)
                        {
                            byte* p = src + ((long)(y * fator + dy) * w + x * fator) * 4;
                            for (int dx = 0; dx < fator; dx++)
                            {
                                b += p[0];
                                g += p[1];
                                r += p[2];
                                p += 4;
                            }
                        }
                        byte* o = linha + x * 4;
                        o[0] = (byte)(b / area);
                        o[1] = (byte)(g / area);
                        o[2] = (byte)(r / area);
                        o[3] = 255;
                    }
                }
            }
        }

        // Desfoque em caixa: cada pixel fica com a media dos vizinhos.
        // Primeiro na horizontal, depois na vertical (muito mais rapido do que tudo de uma vez).
        // A vertical tambem anda linha a linha (com uma soma por coluna), que e a ordem
        // em que os pixeis estao na memoria: assim e muito mais rapido.
        // temp = memoria de trabalho do mesmo tamanho (para nao criar uma nova a cada passagem)
        public static unsafe void DesfocarCaixa(byte[] px, byte[] temp, int w, int h, int raio)
        {
            raio = Util.Limitar(raio, 1, 120);
            int janela = raio * 2 + 1;
            // dividir por "janela" = multiplicar e deslocar (mais rapido)
            int mult = (65536 + janela / 2) / janela;
            int passo = w * 4;
            int[] somas = new int[w * 3];

            fixed (byte* p = px)
            fixed (byte* t = temp)
            fixed (int* soma = somas)
            {
                // horizontal: px -> temp
                for (int y = 0; y < h; y++)
                {
                    byte* linha = p + (long)y * passo;
                    byte* saida = t + (long)y * passo;
                    int sb = 0, sg = 0, sr = 0;
                    for (int k = -raio; k <= raio; k++)
                    {
                        byte* q = linha + Limitar(k, 0, w - 1) * 4;
                        sb += q[0]; sg += q[1]; sr += q[2];
                    }
                    for (int x = 0; x < w; x++)
                    {
                        byte* o = saida + x * 4;
                        o[0] = (byte)((sb * mult + 32768) >> 16);
                        o[1] = (byte)((sg * mult + 32768) >> 16);
                        o[2] = (byte)((sr * mult + 32768) >> 16);
                        o[3] = 255;
                        byte* sai = linha + Limitar(x - raio, 0, w - 1) * 4;
                        byte* entra = linha + Limitar(x + raio + 1, 0, w - 1) * 4;
                        sb += entra[0] - sai[0];
                        sg += entra[1] - sai[1];
                        sr += entra[2] - sai[2];
                    }
                }

                // vertical: temp -> px
                for (int k = -raio; k <= raio; k++)
                {
                    byte* linha = t + (long)Limitar(k, 0, h - 1) * passo;
                    for (int x = 0; x < w; x++)
                    {
                        soma[x * 3] += linha[x * 4];
                        soma[x * 3 + 1] += linha[x * 4 + 1];
                        soma[x * 3 + 2] += linha[x * 4 + 2];
                    }
                }
                for (int y = 0; y < h; y++)
                {
                    byte* o = p + (long)y * passo;
                    byte* sai = t + (long)Limitar(y - raio, 0, h - 1) * passo;
                    byte* entra = t + (long)Limitar(y + raio + 1, 0, h - 1) * passo;
                    for (int x = 0; x < w; x++)
                    {
                        int i3 = x * 3;
                        int i4 = x * 4;
                        o[i4] = (byte)((soma[i3] * mult + 32768) >> 16);
                        o[i4 + 1] = (byte)((soma[i3 + 1] * mult + 32768) >> 16);
                        o[i4 + 2] = (byte)((soma[i3 + 2] * mult + 32768) >> 16);
                        o[i4 + 3] = 255;
                        soma[i3] += entra[i4] - sai[i4];
                        soma[i3 + 1] += entra[i4 + 1] - sai[i4 + 1];
                        soma[i3 + 2] += entra[i4 + 2] - sai[i4 + 2];
                    }
                }
            }
        }

        private static int Limitar(int v, int min, int max)
        {
            if (v < min)
            {
                return min;
            }
            else if (v > max)
            {
                return max;
            }
            return v;
        }
    }
}
