using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Aro.Nativo;

namespace Aro.Vidro
{
    // O que esta por tras da barra de tarefas, ao vivo (o anel usa uma foto parada; ver CapturaEcra).
    //
    // A janela da barra nao aparece nas capturas do ecra (WDA_EXCLUDEFROMCAPTURE), por isso
    // podemos fotografar o sitio dela e ver o que esta por tras: papel de parede, janelas, videos.
    //
    // Para gastar pouco:
    //  - so se fotografa a faixa da barra, e so a parte que se ve;
    //  - se nada mudou, nao se desenha nada e fotografa-se cada vez menos (ate 4 vezes por segundo);
    //  - se muda (video, janela a mexer), sobe ate 30 vezes por segundo;
    //  - com a barra escondida ou o ecra desligado, para completamente.
    public class FundoVivo : IDisposable
    {
        private const int EsperaRapida = 33;
        private const int EsperaMedia = 100;
        private const int EsperaLenta = 250;
        private const int Reducao = 2;      // a imagem desfocada tem metade do tamanho

        public WriteableBitmap Nitida;
        public WriteableBitmap Desfocada;

        private readonly Dispatcher interfaceUi;
        private readonly AutoResetEvent acordar = new AutoResetEvent(false);
        private readonly object trinco = new object();
        private Thread trabalhador;
        private volatile bool ligado = false;
        private volatile bool acabou = false;
        private volatile bool porMostrar = false;   // a interface ainda nao mostrou a ultima foto

        // so mexer com o trinco fechado
        private Win32.RECT faixa;
        private int w, h;
        private int zona0, zona1;           // colunas que se veem (a barra)
        private double desfoque;
        private IntPtr dcMemoria = IntPtr.Zero;
        private IntPtr bitmap = IntPtr.Zero;
        private IntPtr antigo = IntPtr.Zero;
        private IntPtr bits = IntPtr.Zero;
        private byte[] atual;
        private byte[] anterior;
        private byte[] pequeno;
        private byte[] temp;
        private int px0, pw, ph;            // zona da imagem desfocada
        private bool forcar = true;




        //Constructor
        //------------------------------------------------------------------

        public FundoVivo()
        {
            interfaceUi = Dispatcher.CurrentDispatcher;
        }




        // Metodos:
        //------------------------------------------------------------------

        // faixa = sitio da barra no ecra (pixeis). Cria as imagens. Chamar na thread da interface.
        public void Configurar(Win32.RECT novaFaixa, double desfoquePixeis)
        {
            lock (trinco)
            {
                desfoque = desfoquePixeis;
                forcar = true;
                bool mesmoTamanho = Nitida != null && novaFaixa.Largura == w && novaFaixa.Altura == h;
                faixa = novaFaixa;
                if (mesmoTamanho == true)
                {
                    return;
                }
                Libertar();
                w = Math.Max(4, novaFaixa.Largura);
                h = Math.Max(4, novaFaixa.Altura);
                zona0 = 0;
                zona1 = w;

                IntPtr dcEcra = Win32.GetDC(IntPtr.Zero);
                dcMemoria = Win32.CreateCompatibleDC(dcEcra);
                Win32.BITMAPINFOHEADER info = CapturaEcra.Cabecalho(w, h);
                bitmap = Win32.CreateDIBSection(dcEcra, ref info, Win32.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
                antigo = Win32.SelectObject(dcMemoria, bitmap);
                Win32.ReleaseDC(IntPtr.Zero, dcEcra);

                atual = new byte[w * h * 4];
                anterior = new byte[w * h * 4];
                pequeno = new byte[(w / Reducao + 1) * (h / Reducao + 1) * 4];
                temp = new byte[pequeno.Length];
                Nitida = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
                Desfocada = new WriteableBitmap(Math.Max(1, w / Reducao), Math.Max(1, h / Reducao), 96, 96, PixelFormats.Bgr32, null);
            }
        }

        // Colunas da faixa onde a barra esta (o resto nao interessa)
        public void DefinirZona(int x0, int x1)
        {
            lock (trinco)
            {
                // numeros pares, para a imagem com metade do tamanho ficar alinhada
                int a = Util.Limitar(x0, 0, w - 4) & ~1;
                int b = Util.Limitar(x1 + 1, a + 4, w) & ~1;
                if (a != zona0 || b != zona1)
                {
                    zona0 = a;
                    zona1 = b;
                    forcar = true;
                }
            }
            acordar.Set();
        }

        public void Ligar()
        {
            if (ligado == true)
            {
                return;
            }
            ligado = true;
            if (trabalhador == null)
            {
                trabalhador = new Thread(Trabalhar);
                trabalhador.IsBackground = true;
                trabalhador.Priority = ThreadPriority.BelowNormal;
                trabalhador.Name = "Aro - vidro da barra";
                trabalhador.Start();
            }
            acordar.Set();
        }

        public void Parar()
        {
            ligado = false;
        }

        // Alguma coisa mudou no ecra (outra janela a frente): fotografar ja
        public void Acordar()
        {
            acordar.Set();
        }

        // Fotografa e mostra na hora (antes de a barra aparecer). Chamar na thread da interface.
        public void CapturarJa()
        {
            lock (trinco)
            {
                forcar = true;
                if (Fotografar() == true)
                {
                    Mostrar();
                }
            }
        }

        // Sem captura: usar uma imagem parada (o papel de parede)
        public void UsarImagem(BitmapSource imagem)
        {
            lock (trinco)
            {
                BitmapSource certa = new TransformedBitmap(imagem, new ScaleTransform(w / (double)imagem.PixelWidth, h / (double)imagem.PixelHeight));
                FormatConvertedBitmap bgr = new FormatConvertedBitmap(certa, PixelFormats.Bgr32, null, 0);
                int lw = Math.Min(w, bgr.PixelWidth);
                int lh = Math.Min(h, bgr.PixelHeight);
                bgr.CopyPixels(new Int32Rect(0, 0, lw, lh), atual, w * 4, 0);
                int z0 = zona0;
                int z1 = zona1;
                zona0 = 0;
                zona1 = w & ~1;
                Desfocar();
                Mostrar();
                zona0 = z0;
                zona1 = z1;
            }
        }

        private void Trabalhar()
        {
            int espera = EsperaRapida;
            int iguais = 0;
            while (acabou == false)
            {
                if (ligado == false)
                {
                    acordar.WaitOne();
                    iguais = 0;
                    espera = EsperaRapida;
                    continue;
                }
                bool mudou = false;
                try
                {
                    if (porMostrar == false)
                    {
                        lock (trinco)
                        {
                            mudou = Fotografar();
                        }
                    }
                    if (mudou == true)
                    {
                        porMostrar = true;
                        interfaceUi.BeginInvoke(DispatcherPriority.Render, new Action(() =>
                        {
                            lock (trinco)
                            {
                                Mostrar();
                            }
                            porMostrar = false;
                        }));
                    }
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "FundoVivo");
                    ligado = false;
                    continue;
                }

                // quanto mais tempo igual, mais devagar
                iguais = mudou || porMostrar ? 0 : iguais + 1;
                if (iguais < 8)
                {
                    espera = EsperaRapida;
                }
                else if (iguais < 30)
                {
                    espera = EsperaMedia;
                }
                else
                {
                    espera = EsperaLenta;
                }
                if (acordar.WaitOne(espera) == true)
                {
                    iguais = 0;
                }
            }
        }

        // true = a imagem mudou desde a ultima vez (e ja esta desfocada, pronta a mostrar)
        private bool Fotografar()
        {
            if (acabou == true || dcMemoria == IntPtr.Zero)
            {
                return false;
            }
            int largura = zona1 - zona0;
            IntPtr dcEcra = Win32.GetDC(IntPtr.Zero);
            bool ok = Win32.BitBlt(dcMemoria, zona0, 0, largura, h, dcEcra, faixa.Left + zona0, faixa.Top, Win32.SRCCOPY);
            Win32.ReleaseDC(IntPtr.Zero, dcEcra);
            if (ok == false)
            {
                // ecra bloqueado ou pedido de administrador: tentar mais tarde
                return false;
            }
            Marshal.Copy(bits, atual, 0, atual.Length);
            if (forcar == false && Iguais(atual, anterior) == true)
            {
                return false;
            }
            forcar = false;
            Buffer.BlockCopy(atual, 0, anterior, 0, atual.Length);
            Desfocar();
            return true;
        }

        private unsafe bool Iguais(byte[] a, byte[] b)
        {
            fixed (byte* pa = a)
            fixed (byte* pb = b)
            {
                for (int y = 0; y < h; y++)
                {
                    long* la = (long*)(pa + ((long)y * w + zona0) * 4);
                    long* lb = (long*)(pb + ((long)y * w + zona0) * 4);
                    // (a zona tem sempre um numero par de pixeis: 8 bytes de cada vez)
                    int n = (zona1 - zona0) / 2;
                    for (int i = 0; i < n; i++)
                    {
                        if (la[i] != lb[i])
                        {
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        // atual -> pequeno (metade do tamanho e desfocado), so na zona da barra
        private unsafe void Desfocar()
        {
            px0 = zona0 / Reducao;
            pw = Math.Min((zona1 - zona0) / Reducao, w / Reducao - px0);
            ph = h / Reducao;
            fixed (byte* origem = atual)
            {
                CapturaEcra.Reduzir(new IntPtr(origem + zona0 * 4), w, Reducao, pequeno, pw, ph);
            }
            int raio = (int)Math.Round(desfoque / Reducao);
            if (raio >= 1)
            {
                for (int i = 0; i < 3; i++)
                {
                    CapturaEcra.DesfocarCaixa(pequeno, temp, pw, ph, raio);
                }
            }
        }

        // Passa a ultima foto para as imagens do WPF (thread da interface, com o trinco fechado)
        private void Mostrar()
        {
            if (acabou == true || Nitida == null || pw <= 0)
            {
                return;
            }
            int x0 = px0 * Reducao;
            int largura = pw * Reducao;
            Nitida.WritePixels(new Int32Rect(x0, 0, largura, h), atual, w * 4, x0, 0);
            Desfocada.WritePixels(new Int32Rect(0, 0, pw, ph), pequeno, pw * 4, px0, 0);
        }

        private void Libertar()
        {
            if (dcMemoria != IntPtr.Zero)
            {
                Win32.SelectObject(dcMemoria, antigo);
                Win32.DeleteObject(bitmap);
                Win32.DeleteDC(dcMemoria);
                dcMemoria = IntPtr.Zero;
                bitmap = IntPtr.Zero;
                bits = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            ligado = false;
            acabou = true;
            acordar.Set();
            lock (trinco)
            {
                Libertar();
            }
        }
    }
}
