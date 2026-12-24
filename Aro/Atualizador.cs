using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Aro.Nativo;

namespace Aro
{
    // O Aro atualiza-se sozinho:
    //
    //  1. Pouco depois de abrir, e de 6 em 6 horas, le o "versao.txt" publicado no GitHub
    //     (duas linhas: a versao e o SHA-256 do Aro.exe).
    //  2. Se for mais nova, descarrega o Aro.exe e confirma que chegou inteiro.
    //  3. Espera que o PC esteja parado, troca o ficheiro e reabre-se.
    //  4. A versao antiga so vai embora depois de a nova dizer que abriu bem. Se nao abrir,
    //     volta a antiga e essa versao nao se tenta outra vez.
    //
    // O Windows nao deixa apagar um .exe aberto, mas deixa mudar-lhe o nome: e assim que se troca.
    public static class Atualizador
    {
        // Onde estao as versoes publicadas (o compilar.yml poe-as la a cada push na main).
        // O repositorio tem de ser publico: o Aro descarrega sem entrar no GitHub.
        private const string Endereco = "https://github.com/thigregoln-alt/DeskStyle/releases/download/atual/";

        public const string ArgumentoAtualizado = "--atualizado";
        private const string NomeSinalAbriu = "Local\\Aro_VersaoNovaAbriu";
        private const int TamanhoMaximo = 50 * 1024 * 1024;
        private const uint SegundosParado = 120;

        private static DispatcherTimer proximaProcura;
        private static DispatcherTimer esperaPcParado;
        private static bool aProcurar = false;
        private static bool aReiniciar = false;

        // O que mostrar nas definicoes
        public static string Estado = "Ainda não procurou";
        // Versao ja descarregada, pronta a entrar (null = nenhuma)
        public static Version Pronta = null;
        public static event Action Mudou;




        // Metodos:
        //------------------------------------------------------------------

        public static Version VersaoAtual
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version; }
        }

        // 2.4.0.17 -> "2.4 (17)"
        public static string Nome(Version v)
        {
            return v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : "") + (v.Revision > 0 ? " (" + v.Revision + ")" : "");
        }

        public static bool AProcurar
        {
            get { return aProcurar; }
        }

        private static string FicheiroNovo
        {
            get { return Path.Combine(Registo.Pasta, "Aro-novo.exe"); }
        }

        private static string FicheiroAntigo
        {
            get { return Util.CaminhoExe + ".antigo"; }
        }

        // A versao que nao abriu bem (para nao a tentar outra vez)
        private static string FicheiroFalhou
        {
            get { return Path.Combine(Registo.Pasta, "versao-falhou.txt"); }
        }

        public static void Iniciar()
        {
            esperaPcParado = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
            esperaPcParado.Interval = TimeSpan.FromSeconds(30);
            esperaPcParado.Tick += (o, e) =>
            {
                if (Pronta == null || Definicoes.Atual.AtualizarSozinho == false)
                {
                    esperaPcParado.Stop();
                }
                else if (PodeReiniciar() == true)
                {
                    AtualizarAgora();
                }
            };

            // a primeira procura espera um pouco, para nao atrasar o arranque do PC
            proximaProcura = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
            proximaProcura.Interval = TimeSpan.FromSeconds(30);
            proximaProcura.Tick += (o, e) =>
            {
                proximaProcura.Interval = TimeSpan.FromHours(6);
                ApagarAntigo();
                if (Definicoes.Atual.AtualizarSozinho == true)
                {
                    Procurar();
                }
            };
            proximaProcura.Start();
        }

        // Ligou ou desligou "Atualizar sozinho" nas definicoes
        public static void AoMudarOpcao()
        {
            if (Definicoes.Atual.AtualizarSozinho == true)
            {
                if (Pronta != null)
                {
                    esperaPcParado.Start();
                }
                else
                {
                    Procurar();
                }
            }
        }

        private static void Avisar(string estado)
        {
            Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                Estado = estado;
                if (Mudou != null)
                {
                    Mudou();
                }
            }));
        }




        //Procurar e descarregar (noutra thread)
        //------------------------------------------------------------------

        public static void Procurar()
        {
            if (aProcurar == true || aReiniciar == true)
            {
                return;
            }
            aProcurar = true;
            Avisar("A procurar...");
            Thread t = new Thread(() =>
            {
                string estado;
                Version pronta = null;
                try
                {
                    estado = ProcurarEmFundo(out pronta);
                }
                catch (WebException ex)
                {
                    HttpWebResponse r = ex.Response as HttpWebResponse;
                    Registo.Escrever("Aviso: nao foi possivel procurar atualizacoes: " + ex.Message);
                    estado = r != null ? "Não há versões publicadas de momento" : "Sem ligação à internet. Tenta outra vez mais tarde";
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "Atualizador.Procurar");
                    estado = "Não foi possível descarregar a versão nova";
                }
                Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    aProcurar = false;
                    // (sem internet, uma versao que ja estava descarregada continua boa)
                    if (pronta != null)
                    {
                        Pronta = pronta;
                        if (Definicoes.Atual.AtualizarSozinho == true)
                        {
                            esperaPcParado.Start();
                        }
                    }
                }));
                Avisar(estado);
            });
            t.IsBackground = true;
            t.Start();
        }

        private static string ProcurarEmFundo(out Version pronta)
        {
            pronta = null;
            string[] linhas = System.Text.Encoding.UTF8.GetString(Descarregar(Endereco + "versao.txt", 4096))
                .Split(new char[] { '\r', '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Version nova;
            if (linhas.Length < 2 || Version.TryParse(linhas[0], out nova) == false)
            {
                throw new InvalidDataException("versao.txt com um formato inesperado");
            }
            if (nova <= VersaoAtual)
            {
                return "Tens a versão mais recente";
            }
            if (File.Exists(FicheiroFalhou) == true && nova.ToString().Equals(File.ReadAllText(FicheiroFalhou).Trim()))
            {
                return "A versão " + Nome(nova) + " não abriu bem neste PC. Fica esta até sair outra";
            }

            string soma = linhas[1];
            if (File.Exists(FicheiroNovo) == false || soma.Equals(Soma(File.ReadAllBytes(FicheiroNovo)), StringComparison.OrdinalIgnoreCase) == false)
            {
                Avisar("A descarregar a versão " + Nome(nova) + "...");
                byte[] exe = Descarregar(Endereco + "Aro.exe", TamanhoMaximo);
                if (soma.Equals(Soma(exe), StringComparison.OrdinalIgnoreCase) == false)
                {
                    throw new InvalidDataException("o Aro.exe descarregado nao bate certo com o versao.txt");
                }
                File.WriteAllBytes(FicheiroNovo, exe);
                Registo.Escrever("Versao " + nova + " descarregada");
            }
            if (nova.Equals(AssemblyName.GetAssemblyName(FicheiroNovo).Version) == false)
            {
                File.Delete(FicheiroNovo);
                throw new InvalidDataException("o Aro.exe descarregado nao e a versao " + nova);
            }
            pronta = nova;
            return "A versão " + Nome(nova) + " está pronta. Entra quando o PC estiver parado";
        }

        private static byte[] Descarregar(string endereco, int maximo)
        {
            HttpWebRequest pedido = (HttpWebRequest)WebRequest.Create(endereco);
            pedido.UserAgent = "Aro";
            pedido.Timeout = 20000;
            pedido.ReadWriteTimeout = 30000;
            using (WebResponse resposta = pedido.GetResponse())
            using (Stream s = resposta.GetResponseStream())
            using (MemoryStream m = new MemoryStream())
            {
                byte[] parte = new byte[32 * 1024];
                int n;
                while ((n = s.Read(parte, 0, parte.Length)) > 0)
                {
                    m.Write(parte, 0, n);
                    if (m.Length > maximo)
                    {
                        throw new InvalidDataException("ficheiro grande demais: " + endereco);
                    }
                }
                return m.ToArray();
            }
        }

        private static string Soma(byte[] dados)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(dados)).Replace("-", "");
            }
        }




        //Trocar pela versao nova
        //------------------------------------------------------------------

        // Reabrir o Aro faz a barra desaparecer por um instante: so quando ninguem esta a olhar.
        // (o Windows sabe dizer se ha um jogo, um filme ou uma apresentacao em ecra inteiro)
        private static bool PodeReiniciar()
        {
            if (App.Ocupado == true || Win32.SegundosSemMexer() < SegundosParado)
            {
                return false;
            }
            int estado;
            if (Win32.SHQueryUserNotificationState(out estado) != 0)
            {
                return true;
            }
            return estado != Win32.QUNS_BUSY && estado != Win32.QUNS_RUNNING_D3D_FULL_SCREEN && estado != Win32.QUNS_PRESENTATION_MODE;
        }

        public static void AtualizarAgora()
        {
            if (Pronta == null || aReiniciar == true)
            {
                return;
            }
            esperaPcParado.Stop();
            string exe = Util.CaminhoExe;
            try
            {
                File.Delete(FicheiroAntigo);
                File.Move(exe, FicheiroAntigo);
                try
                {
                    File.Move(FicheiroNovo, exe);
                }
                catch
                {
                    File.Move(FicheiroAntigo, exe);
                    throw;
                }
            }
            catch (Exception ex)
            {
                // ex.: o Aro.exe esta numa pasta onde so o administrador escreve
                Registo.Erro(ex, "Atualizador.AtualizarAgora");
                Pronta = null;
                Avisar("O Windows não deixa trocar o Aro.exe nesta pasta. Muda-o para outra pasta");
                return;
            }
            Registo.Escrever("A mudar da versao " + VersaoAtual + " para a " + Pronta);
            aReiniciar = true;
            App.Sair();
        }

        // Corre na versao antiga, ja com tudo fechado: abre a nova e so acaba quando ela disser que abriu
        public static void Terminar()
        {
            if (aReiniciar == false)
            {
                return;
            }
            string exe = Util.CaminhoExe;
            try
            {
                using (EventWaitHandle abriu = new EventWaitHandle(false, EventResetMode.ManualReset, NomeSinalAbriu))
                {
                    abriu.Reset();
                    Process nova = null;
                    try
                    {
                        nova = Abrir(exe, ArgumentoAtualizado);
                    }
                    catch (Exception ex)
                    {
                        Registo.Erro(ex, "Atualizador.Terminar");
                    }
                    if (nova != null)
                    {
                        for (int i = 0; i < 60; i++)
                        {
                            if (abriu.WaitOne(500) == true)
                            {
                                return;
                            }
                            if (nova.HasExited == true)
                            {
                                break;
                            }
                        }
                        if (nova.HasExited == false)
                        {
                            nova.Kill();
                            nova.WaitForExit(5000);
                        }
                    }
                }

                Registo.Escrever("A versao " + Pronta + " nao abriu bem: volta a " + VersaoAtual);
                File.WriteAllText(FicheiroFalhou, Pronta.ToString());
                // (muda-se o nome em vez de apagar: o ajudante da barra pode ainda ter o ficheiro aberto)
                string estragado = exe + ".falhou";
                File.Delete(estragado);
                File.Move(exe, estragado);
                File.Move(FicheiroAntigo, exe);
                Abrir(exe, "");
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Atualizador.Terminar");
            }
        }

        private static Process Abrir(string exe, string argumentos)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, argumentos);
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            return Process.Start(psi);
        }

        // Corre na versao nova, no fim do arranque: a antiga ja pode ir embora
        public static void DizerQueAbriu()
        {
            EventWaitHandle abriu;
            if (EventWaitHandle.TryOpenExisting(NomeSinalAbriu, out abriu) == true)
            {
                abriu.Set();
                abriu.Dispose();
            }
        }

        private static void ApagarAntigo()
        {
            foreach (string f in new string[] { FicheiroAntigo, Util.CaminhoExe + ".falhou" })
            {
                try
                {
                    File.Delete(f);
                }
                catch (Exception ex)
                {
                    // fica para a proxima
                    Registo.Escrever("Aviso: nao foi possivel apagar " + f + ": " + ex.Message);
                }
            }
        }
    }
}
