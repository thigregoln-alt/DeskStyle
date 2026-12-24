using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Aro.Nativo;
using Aro.Teclado;

namespace Aro
{
    // Icone do Aro na bandeja do sistema (ao pe do relogio), com o menu
    // Abrir / Personalizar / Sair.
    //
    // Feito diretamente com as funcoes do Windows (Shell_NotifyIcon), sem o WinForms:
    // assim o programa nao precisa de carregar o WinForms inteiro so para um icone (menos RAM).
    public class Bandeja : IDisposable
    {
        private const uint IdIcone = 1;
        private const int MensagemIcone = Win32.WM_APP + 1;

        private const uint ItemAbrir = 1;
        private const uint ItemPersonalizar = 2;
        private const uint ItemRegisto = 3;
        private const uint ItemSair = 4;
        private const uint ItemBarra = 5;
        private const uint ItemAtualizar = 6;
        private const uint ItemFundo = 7;

        private HwndSource janela;
        private IntPtr hIcone = IntPtr.Zero;
        private uint mensagemBarraCriada;
        private string dica = "Aro";
        private bool adicionado = false;




        //Constructor
        //------------------------------------------------------------------

        public Bandeja()
        {
            // janela invisivel so para receber os cliques no icone
            HwndSourceParameters p = new HwndSourceParameters("Aro_Bandeja");
            p.WindowStyle = 0;
            p.ExtendedWindowStyle = (int)Win32.WS_EX_TOOLWINDOW;
            p.Width = 0;
            p.Height = 0;
            janela = new HwndSource(p);
            janela.AddHook(AoReceberMensagem);

            // quando o Explorador reinicia, a bandeja e criada de novo e temos de voltar a por o icone
            mensagemBarraCriada = Win32.RegisterWindowMessage("TaskbarCreated");

            hIcone = CarregarIcone();
            AtualizarTexto();
            Adicionar();
        }




        // Metodos:
        //------------------------------------------------------------------

        private Win32.NOTIFYICONDATA Dados()
        {
            Win32.NOTIFYICONDATA d = new Win32.NOTIFYICONDATA();
            d.cbSize = Marshal.SizeOf(typeof(Win32.NOTIFYICONDATA));
            d.hWnd = janela.Handle;
            d.uID = IdIcone;
            d.szTip = "";
            d.szInfo = "";
            d.szInfoTitle = "";
            return d;
        }

        private void Adicionar()
        {
            Win32.NOTIFYICONDATA d = Dados();
            d.uFlags = Win32.NIF_MESSAGE | Win32.NIF_ICON | Win32.NIF_TIP;
            d.uCallbackMessage = MensagemIcone;
            d.hIcon = hIcone;
            d.szTip = dica;
            adicionado = Win32.Shell_NotifyIcon(Win32.NIM_ADD, ref d);
            if (adicionado == false)
            {
                Registo.Escrever("Aviso: nao foi possivel por o icone na bandeja");
            }
        }

        public void AtualizarTexto()
        {
            dica = "Aro  ·  " + AtalhoTeclado.NomeAtalho();
            if (adicionado == false)
            {
                return;
            }
            Win32.NOTIFYICONDATA d = Dados();
            d.uFlags = Win32.NIF_TIP;
            d.szTip = dica;
            Win32.Shell_NotifyIcon(Win32.NIM_MODIFY, ref d);
        }

        public void MostrarBalao(string titulo, string texto)
        {
            if (adicionado == false)
            {
                return;
            }
            Win32.NOTIFYICONDATA d = Dados();
            d.uFlags = Win32.NIF_INFO;
            d.szInfoTitle = titulo;
            d.szInfo = texto;
            d.dwInfoFlags = Win32.NIIF_USER | Win32.NIIF_LARGE_ICON;
            d.hBalloonIcon = hIcone;
            Win32.Shell_NotifyIcon(Win32.NIM_MODIFY, ref d);
        }

        private IntPtr AoReceberMensagem(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool tratado)
        {
            if (msg == MensagemIcone)
            {
                int rato = lParam.ToInt32() & 0xFFFF;
                if (rato == Win32.WM_LBUTTONUP)
                {
                    App.AbrirAnelFixo();
                    tratado = true;
                }
                else if (rato == Win32.WM_RBUTTONUP)
                {
                    MostrarMenu();
                    tratado = true;
                }
            }
            else if (mensagemBarraCriada != 0 && msg == (int)mensagemBarraCriada)
            {
                Adicionar();
            }
            return IntPtr.Zero;
        }

        private void MostrarMenu()
        {
            IntPtr menu = Win32.CreatePopupMenu();
            try
            {
                Win32.AppendMenu(menu, Win32.MF_STRING, new UIntPtr(ItemAbrir), "Abrir o Aro\t" + AtalhoTeclado.NomeAtalho());
                Win32.AppendMenu(menu, Win32.MF_STRING, new UIntPtr(ItemPersonalizar), "Definições");
                Win32.AppendMenu(menu, Win32.MF_STRING | (Definicoes.Atual.BarraTarefas ? Win32.MF_CHECKED : 0), new UIntPtr(ItemBarra), "Barra de tarefas do Aro");
                Win32.AppendMenu(menu, Win32.MF_STRING | (Definicoes.Atual.FundoAnimado ? Win32.MF_CHECKED : 0), new UIntPtr(ItemFundo), "Fundo animado");
                Win32.AppendMenu(menu, Win32.MF_STRING, new UIntPtr(ItemRegisto), "Abrir a pasta do registo");
                if (Atualizador.Pronta != null)
                {
                    Win32.AppendMenu(menu, Win32.MF_STRING, new UIntPtr(ItemAtualizar), "Atualizar para a versão " + Atualizador.Nome(Atualizador.Pronta));
                }
                Win32.AppendMenu(menu, Win32.MF_SEPARATOR, UIntPtr.Zero, null);
                Win32.AppendMenu(menu, Win32.MF_STRING, new UIntPtr(ItemSair), "Sair");
                Win32.SetMenuDefaultItem(menu, ItemAbrir, 0);

                Win32.POINT p;
                Win32.GetCursorPos(out p);
                // sem isto o menu nao fecha quando se clica fora dele (regra antiga do Windows)
                Win32.SetForegroundWindow(janela.Handle);
                int escolha = Win32.TrackPopupMenuEx(menu, Win32.TPM_RETURNCMD | Win32.TPM_RIGHTBUTTON | Win32.TPM_NONOTIFY, p.X, p.Y, janela.Handle, IntPtr.Zero);
                Win32.PostMessage(janela.Handle, Win32.WM_NULL, IntPtr.Zero, IntPtr.Zero);

                if (escolha == ItemAbrir)
                {
                    App.AbrirAnelFixo();
                }
                else if (escolha == ItemPersonalizar)
                {
                    App.AbrirDefinicoes();
                }
                else if (escolha == ItemBarra)
                {
                    App.MudarBarra(Definicoes.Atual.BarraTarefas == false);
                }
                else if (escolha == ItemFundo)
                {
                    App.MudarFundo(Definicoes.Atual.FundoAnimado == false);
                }
                else if (escolha == ItemRegisto)
                {
                    Janelas.Acoes.Abrir(Registo.Pasta);
                }
                else if (escolha == ItemAtualizar)
                {
                    Atualizador.AtualizarAgora();
                }
                else if (escolha == ItemSair)
                {
                    App.Sair();
                }
            }
            finally
            {
                Win32.DestroyMenu(menu);
            }
        }

        // Le o aro.ico e escolhe a imagem do tamanho certo para a bandeja
        private static IntPtr CarregarIcone()
        {
            try
            {
                int tamanho = 16;
                try
                {
                    tamanho = Win32.GetSystemMetricsForDpi(Win32.SM_CXSMICON, Win32.GetDpiForSystem());
                }
                catch
                {
                    tamanho = Win32.GetSystemMetrics(Win32.SM_CXSMICON);
                }
                if (tamanho <= 0)
                {
                    tamanho = 16;
                }

                byte[] ico;
                Uri uri = new Uri("pack://application:,,,/Recursos/aro.ico");
                using (Stream s = Application.GetResourceStream(uri).Stream)
                using (MemoryStream m = new MemoryStream())
                {
                    s.CopyTo(m);
                    ico = m.ToArray();
                }

                // cabecalho do .ico: 6 bytes, depois 16 bytes por imagem
                int quantas = BitConverter.ToUInt16(ico, 4);
                int melhor = -1;
                int melhorLado = int.MaxValue;
                int maior = -1;
                int maiorLado = 0;
                for (int i = 0; i < quantas; i++)
                {
                    int e = 6 + i * 16;
                    int lado = ico[e] == 0 ? 256 : ico[e];
                    if (lado >= tamanho && lado < melhorLado)
                    {
                        melhor = i;
                        melhorLado = lado;
                    }
                    if (lado > maiorLado)
                    {
                        maior = i;
                        maiorLado = lado;
                    }
                }
                if (melhor < 0)
                {
                    melhor = maior;
                }
                int entrada = 6 + melhor * 16;
                int bytes = BitConverter.ToInt32(ico, entrada + 8);
                int inicio = BitConverter.ToInt32(ico, entrada + 12);
                byte[] imagem = new byte[bytes];
                Array.Copy(ico, inicio, imagem, 0, bytes);
                IntPtr h = Win32.CreateIconFromResourceEx(imagem, (uint)bytes, true, 0x00030000, tamanho, tamanho, 0);
                if (h == IntPtr.Zero)
                {
                    Registo.Escrever("Aviso: nao foi possivel criar o icone da bandeja");
                }
                return h;
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "CarregarIcone");
                return IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            if (adicionado == true)
            {
                Win32.NOTIFYICONDATA d = Dados();
                Win32.Shell_NotifyIcon(Win32.NIM_DELETE, ref d);
                adicionado = false;
            }
            if (hIcone != IntPtr.Zero)
            {
                Win32.DestroyIcon(hIcone);
                hIcone = IntPtr.Zero;
            }
            if (janela != null)
            {
                janela.Dispose();
                janela = null;
            }
        }
    }
}
