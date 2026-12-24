using System;
using System.Runtime.InteropServices;
using Aro.Nativo;

namespace Aro.Fundo
{
    // Por onde o Windows avisa do que se passa com o video
    [ComImport, Guid("fee7c112-e776-42b5-9bbf-0048524e2bd5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFMediaEngineNotify
    {
        void EventNotify(uint tipo, IntPtr parametro1, uint parametro2);
    }

    // Uma janela onde o video aparece (uma por monitor)
    public class TelaVideo
    {
        public IntPtr Janela;
        public int Largura, Altura;
        public bool Tapada = false;         // ninguem a ve: nao se desenha
        public bool ComImagem = false;      // ja recebeu pelo menos uma imagem
        public IntPtr Cadeia = IntPtr.Zero; // IDXGISwapChain
        public IntPtr Imagem = IntPtr.Zero; // ID3D11Texture2D
    }

    // Toca um video em ciclo, sem som, com o leitor que ja vem no Windows (Media Foundation).
    // O video e descodificado pela placa grafica e fica sempre na memoria dela.
    //
    // As funcoes chamam-se pela posicao na tabela de cada objeto (como no CompiladorShader.cs):
    // assim nao e preciso nenhuma DLL ao lado do Aro.exe.
    // Tudo e chamado na thread do fundo, menos o EventNotify, que so marca o que aconteceu.
    public unsafe class MotorVideo : IMFMediaEngineNotify, IDisposable
    {
        private const uint EventoErro = 5;
        private const uint EventoDadosLidos = 10;
        private const uint EventoAcabou = 19;

        private const uint D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20;
        private const uint D3D11_CREATE_DEVICE_VIDEO_SUPPORT = 0x800;
        private const int DXGI_FORMAT_B8G8R8A8_UNORM = 87;
        private const uint MF_MEDIA_ENGINE_FORCEMUTE = 0x4;

        private static readonly Guid ClsidFabrica = new Guid("b44392da-499b-446b-a4cb-005fead0e6d5");
        private static readonly Guid IidFabrica = new Guid("4d645ace-26aa-4688-9be1-df3516990b93");
        private static readonly Guid IidThreads = new Guid("9b7e4e00-342c-4106-a19f-4f2704f689f0");
        private static readonly Guid IidDxgiDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        private static readonly Guid IidDxgiFactory = new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369");
        private static readonly Guid IidTextura = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        private static readonly Guid AtributoAvisos = new Guid("c60381b8-83a4-41f8-a3d0-de05076849a9");
        private static readonly Guid AtributoPlaca = new Guid("065702da-1094-486d-8617-ee7cc4ee4648");
        private static readonly Guid AtributoFormato = new Guid("5066893c-8cf9-42bc-8b8a-472212e52726");

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_SWAP_CHAIN_DESC
        {
            public uint Width, Height, RefreshNum, RefreshDen;
            public int Format, ScanlineOrdering, Scaling;
            public uint SampleCount, SampleQuality;
            public uint BufferUsage, BufferCount;
            public IntPtr OutputWindow;
            public int Windowed, SwapEffect;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetanguloVideo
        {
            public float Left, Top, Right, Bottom;
        }

        [DllImport("d3d11.dll")]
        private static extern int D3D11CreateDevice(IntPtr adaptador, int tipo, IntPtr software, uint flags, IntPtr niveis, uint numNiveis,
            uint versao, out IntPtr placa, out int nivel, out IntPtr contexto);

        [DllImport("mfplat.dll")]
        private static extern int MFStartup(uint versao, uint flags);

        [DllImport("mfplat.dll")]
        private static extern int MFShutdown();

        [DllImport("mfplat.dll")]
        private static extern int MFCreateAttributes(out IntPtr atributos, uint tamanho);

        [DllImport("mfplat.dll")]
        private static extern int MFCreateDXGIDeviceManager(out uint senha, out IntPtr gestor);

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(ref Guid clsid, IntPtr fora, uint contexto, ref Guid iid, out IntPtr objeto);

        private bool mfLigado = false;
        private IntPtr placa = IntPtr.Zero;
        private IntPtr contexto = IntPtr.Zero;
        private IntPtr fabricaDxgi = IntPtr.Zero;
        private IntPtr gestor = IntPtr.Zero;
        private IntPtr motor = IntPtr.Zero;

        private volatile int erro = 0;
        private volatile bool dadosLidos = false;
        private volatile bool chegouAoFim = false;
        private double irPara = 0;
        private bool deviaTocar = false;
        private bool comecou = false;
        private string ficheiroAberto = null;
        private uint larguraVideo = 0, alturaVideo = 0;




        // Metodos:
        //------------------------------------------------------------------

        // 0 = tudo bem. Senao, o codigo do erro do video (1 a 4) que o Windows deu
        public int Erro
        {
            get { return erro; }
        }

        public bool Aberto
        {
            get { return motor != IntPtr.Zero; }
        }

        private static void Ver(int hr, string onde)
        {
            if (hr < 0)
            {
                throw new COMException(onde, hr);
            }
        }

        private static IntPtr* Tabela(IntPtr objeto)
        {
            return *(IntPtr**)objeto;
        }

        private static void Largar(ref IntPtr objeto)
        {
            if (objeto != IntPtr.Zero)
            {
                Marshal.Release(objeto);
                objeto = IntPtr.Zero;
            }
        }

        private static IntPtr Pedir(IntPtr objeto, Guid iid, string onde)
        {
            IntPtr r;
            Ver(Marshal.QueryInterface(objeto, ref iid, out r), onde);
            return r;
        }

        public void LigarPlaca()
        {
            Ver(MFStartup(0x00020070, 1), "MFStartup");
            mfLigado = true;
            int nivel;
            int hr = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_VIDEO_SUPPORT,
                IntPtr.Zero, 0, 7, out placa, out nivel, out contexto);
            if (hr < 0)
            {
                // placa sem descodificador de video: o Windows descodifica no processador
                Registo.Escrever("Aviso: a placa grafica nao descodifica video (0x" + hr.ToString("X8") + ")");
                Ver(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                    IntPtr.Zero, 0, 7, out placa, out nivel, out contexto), "D3D11CreateDevice");
            }

            // o leitor usa a placa noutras threads
            IntPtr threads = Pedir(placa, IidThreads, "ID3D10Multithread");
            ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Tabela(threads)[5])(threads, 1);
            Largar(ref threads);

            IntPtr dxgi = Pedir(placa, IidDxgiDevice, "IDXGIDevice");
            IntPtr adaptador = IntPtr.Zero;
            try
            {
                Ver(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Tabela(dxgi)[7])(dxgi, &adaptador), "GetAdapter");
                Guid iid = IidDxgiFactory;
                IntPtr f = IntPtr.Zero;
                Ver(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Tabela(adaptador)[6])(adaptador, &iid, &f), "GetParent");
                fabricaDxgi = f;
            }
            finally
            {
                Largar(ref adaptador);
                Largar(ref dxgi);
            }

            uint senha;
            Ver(MFCreateDXGIDeviceManager(out senha, out gestor), "MFCreateDXGIDeviceManager");
            Ver(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int>)Tabela(gestor)[7])(gestor, placa, senha), "ResetDevice");
        }

        // Prepara a janela para receber imagens
        public void LigarTela(TelaVideo t)
        {
            DXGI_SWAP_CHAIN_DESC d = new DXGI_SWAP_CHAIN_DESC();
            d.Width = (uint)t.Largura;
            d.Height = (uint)t.Altura;
            d.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            d.SampleCount = 1;
            d.BufferUsage = 0x20;       // DXGI_USAGE_RENDER_TARGET_OUTPUT
            d.BufferCount = 1;
            d.OutputWindow = t.Janela;
            d.Windowed = 1;
            // 0 = DISCARD (copia para a janela). Os modos "flip", mais novos, nao funcionam
            // com janelas em camadas, e no Windows 11 24H2 o fundo tem de ser uma delas.
            d.SwapEffect = 0;
            IntPtr cadeia = IntPtr.Zero;
            Ver(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, DXGI_SWAP_CHAIN_DESC*, IntPtr*, int>)Tabela(fabricaDxgi)[10])
                (fabricaDxgi, placa, &d, &cadeia), "CreateSwapChain");
            t.Cadeia = cadeia;
            Guid iid = IidTextura;
            IntPtr imagem = IntPtr.Zero;
            Ver(((delegate* unmanaged[Stdcall]<IntPtr, uint, Guid*, IntPtr*, int>)Tabela(cadeia)[9])(cadeia, 0, &iid, &imagem), "GetBuffer");
            t.Imagem = imagem;
        }

        public static void DesligarTela(TelaVideo t)
        {
            Largar(ref t.Imagem);
            Largar(ref t.Cadeia);
        }

        // posicao = segundo do video onde comeca
        public void Abrir(string ficheiro, double posicao)
        {
            Fechar();
            erro = 0;
            dadosLidos = false;
            chegouAoFim = false;
            irPara = posicao;
            ficheiroAberto = ficheiro;
            deviaTocar = false;
            comecou = false;
            larguraVideo = 0;
            alturaVideo = 0;

            IntPtr atributos = IntPtr.Zero;
            IntPtr fabrica = IntPtr.Zero;
            IntPtr avisos = IntPtr.Zero;
            IntPtr caminho = IntPtr.Zero;
            try
            {
                Ver(MFCreateAttributes(out atributos, 3), "MFCreateAttributes");
                avisos = Marshal.GetComInterfaceForObject(this, typeof(IMFMediaEngineNotify));
                delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr, int> porObjeto = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr, int>)Tabela(atributos)[27];
                delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int> porNumero = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Tabela(atributos)[21];
                Guid g = AtributoAvisos;
                Ver(porObjeto(atributos, &g, avisos), "MF_MEDIA_ENGINE_CALLBACK");
                g = AtributoPlaca;
                Ver(porObjeto(atributos, &g, gestor), "MF_MEDIA_ENGINE_DXGI_MANAGER");
                g = AtributoFormato;
                Ver(porNumero(atributos, &g, DXGI_FORMAT_B8G8R8A8_UNORM), "MF_MEDIA_ENGINE_VIDEO_OUTPUT_FORMAT");

                Guid clsid = ClsidFabrica;
                Guid iid = IidFabrica;
                Ver(CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out fabrica), "MFMediaEngineClassFactory");
                IntPtr m = IntPtr.Zero;
                Ver(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr*, int>)Tabela(fabrica)[3])
                    (fabrica, MF_MEDIA_ENGINE_FORCEMUTE, atributos, &m), "CreateInstance");
                motor = m;

                Ver(((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Tabela(motor)[31])(motor, 1), "SetLoop");
                caminho = Marshal.StringToBSTR(ficheiro);
                Ver(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Tabela(motor)[6])(motor, caminho), "SetSource");
            }
            finally
            {
                if (caminho != IntPtr.Zero)
                {
                    Marshal.FreeBSTR(caminho);
                }
                Largar(ref avisos);
                Largar(ref fabrica);
                Largar(ref atributos);
            }
        }

        // Fecha o video e larga a memoria dele. A ultima imagem continua nas janelas.
        public void Fechar()
        {
            if (motor != IntPtr.Zero)
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, int>)Tabela(motor)[42])(motor);
                Largar(ref motor);
            }
        }

        public double Posicao
        {
            get
            {
                if (motor == IntPtr.Zero)
                {
                    return 0;
                }
                // (ainda esta a abrir)
                if (comecou == false)
                {
                    return irPara;
                }
                return ((delegate* unmanaged[Stdcall]<IntPtr, double>)Tabela(motor)[16])(motor);
            }
        }

        public void Tocar(bool tocar)
        {
            if (motor == IntPtr.Zero || tocar == deviaTocar)
            {
                return;
            }
            deviaTocar = tocar;
            // (se o video ainda esta a abrir, o Comecar trata disto)
            if (comecou == true)
            {
                PlayOuPausa();
            }
        }

        private void PlayOuPausa()
        {
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, int>)Tabela(motor)[deviaTocar ? 32 : 33])(motor);
            Ver(hr, deviaTocar ? "Play" : "Pause");
        }

        // O video ja abriu: ir para o sitio onde estava e tocar
        private bool Comecar()
        {
            uint w = 0, h = 0;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint*, uint*, int>)Tabela(motor)[40])(motor, &w, &h);
            if (hr < 0 || w == 0 || h == 0)
            {
                return false;
            }
            larguraVideo = w;
            alturaVideo = h;
            if (irPara > 0)
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, double, int>)Tabela(motor)[17])(motor, irPara);
            }
            comecou = true;
            PlayOuPausa();
            return true;
        }

        // Ha uma imagem nova do video?
        public bool TemImagem()
        {
            if (motor == IntPtr.Zero || dadosLidos == false)
            {
                return false;
            }
            if (comecou == false && Comecar() == false)
            {
                return false;
            }
            if (chegouAoFim == true)
            {
                // o ciclo e feito pelo Windows (SetLoop); isto e so para o caso de ele parar no fim
                chegouAoFim = false;
                if (((delegate* unmanaged[Stdcall]<IntPtr, double, int>)Tabela(motor)[17])(motor, 0) < 0)
                {
                    // nem voltar ao inicio deixa: abrir outra vez
                    Abrir(ficheiroAberto, 0);
                    Tocar(true);
                    return false;
                }
                PlayOuPausa();
            }
            long tempo;
            return ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)Tabela(motor)[44])(motor, &tempo) == 0;
        }

        // Poe a imagem atual na janela. Enche o ecra todo e corta o que sobra (nunca estica).
        public void Desenhar(TelaVideo t)
        {
            double ecra = t.Largura / (double)t.Altura;
            double video = larguraVideo / (double)alturaVideo;
            RetanguloVideo origem = new RetanguloVideo();
            origem.Right = 1;
            origem.Bottom = 1;
            if (video > ecra)
            {
                float sobra = (float)((1 - ecra / video) / 2);
                origem.Left = sobra;
                origem.Right = 1 - sobra;
            }
            else
            {
                float sobra = (float)((1 - video / ecra) / 2);
                origem.Top = sobra;
                origem.Bottom = 1 - sobra;
            }
            Win32.RECT destino = new Win32.RECT();
            destino.Right = t.Largura;
            destino.Bottom = t.Altura;
            uint preto = 0xFF000000;
            Ver(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, RetanguloVideo*, Win32.RECT*, uint*, int>)Tabela(motor)[43])
                (motor, t.Imagem, &origem, &destino, &preto), "TransferVideoFrame");
            Ver(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)Tabela(t.Cadeia)[8])(t.Cadeia, 0, 0), "Present");
            t.ComImagem = true;
        }

        // (chamado pelo Windows, noutra thread)
        public void EventNotify(uint tipo, IntPtr parametro1, uint parametro2)
        {
            if (tipo == EventoErro)
            {
                erro = Math.Max(1, (int)parametro1.ToInt64());
                Registo.Escrever("Fundo animado: o video deu o erro " + parametro1 + " (0x" + parametro2.ToString("X8") + ")");
            }
            else if (tipo == EventoDadosLidos)
            {
                dadosLidos = true;
            }
            else if (tipo == EventoAcabou)
            {
                chegouAoFim = true;
            }
        }

        public void Dispose()
        {
            Fechar();
            Largar(ref gestor);
            Largar(ref fabricaDxgi);
            Largar(ref contexto);
            Largar(ref placa);
            if (mfLigado == true)
            {
                mfLigado = false;
                MFShutdown();
            }
        }
    }
}
