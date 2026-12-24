using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Aro
{
    // Uma app fixada no anel (fica sempre no mesmo sitio, mesmo fechada)
    [DataContract]
    public class AppFixada
    {
        [DataMember] public string Chave { get; set; }
        [DataMember] public string Nome { get; set; }
        [DataMember] public string Caminho { get; set; }
        [DataMember] public string Aumid { get; set; }
        // atalho (.lnk) por onde abrir a app, se veio da barra do Windows
        [DataMember(EmitDefaultValue = false)] public string Ligacao { get; set; }
    }

    // Todas as definicoes do utilizador.
    // Ficam em %APPDATA%\Aro\definicoes.json
    // (cada [DataMember] e um campo do ficheiro)
    [DataContract]
    public class Definicoes
    {
        public static Definicoes Atual = new Definicoes();

        // Avisa quem precisa (ex.: anel, atalho) que alguma coisa mudou
        public static event Action Mudou;

        private static DispatcherTimer temporizadorGuardar;




        //Atributos (com valores predefinidos)
        //------------------------------------------------------------------

        // Versao das definicoes (para atualizar ficheiros antigos)
        // (fica 0 quando o ficheiro antigo nao tem este campo)
        [DataMember] public int Versao { get; set; } = 0;

        // Teclas que abrem o anel:
        //   "AltQ"      Alt + Q (como o Alt + Tab: Q passa para a app seguinte, soltar o Alt abre)
        //   "AltTab"    Alt + Tab (no lugar do do Windows)
        //   "CtrlAlt", "CtrlWin", "CtrlShift"   segurar as duas teclas, apontar com o rato e soltar
        [DataMember] public string Atalho { get; set; } = "AltQ";
        // So para Ctrl + ...: tempo a segurar as teclas antes do anel aparecer (ms).
        // Evita que o anel apareca quando usas atalhos de outras apps (ex.: Ctrl + Shift + Esc).
        [DataMember] public int AtrasoAbrir { get; set; } = 70;

        // Da versao anterior (so serve para converter ficheiros antigos)
        [DataMember(EmitDefaultValue = false)]
        public bool? UsarAltTab { get; set; } = null;

        // 1.0 = 100% (anel com 400 DIP de diametro)
        [DataMember] public double Tamanho { get; set; } = 1.0;
        // Quanto o anel "derrete" para o lado da selecao (0 = nada, 1 = normal, 2 = muito)
        [DataMember] public double Flexibilidade { get; set; } = 1.0;
        // "Claro" (vidro transparente, como o da Apple) ou "Escuro" (vidro fumado)
        [DataMember] public string Tema { get; set; } = "Claro";
        [DataMember] public double Desfoque { get; set; } = 4;
        [DataMember] public double Refracao { get; set; } = 24;
        [DataMember] public double Brilho { get; set; } = 0.85;
        [DataMember] public double EscurecerFundo { get; set; } = 0.10;

        [DataMember] public bool Animacoes { get; set; } = true;
        [DataMember] public double VelocidadeAnimacao { get; set; } = 1.0;
        [DataMember] public bool MostrarPrevisoes { get; set; } = true;
        [DataMember] public bool MostrarMedia { get; set; } = true;
        [DataMember] public bool IniciarComWindows { get; set; } = true;
        // descarregar e instalar sozinho as versoes novas do Aro
        [DataMember] public bool AtualizarSozinho { get; set; } = true;
        [DataMember] public bool PrimeiraVez { get; set; } = true;

        [DataMember] public List<AppFixada> AppsFixadas { get; set; } = new List<AppFixada>();

        // Barra de tarefas do Aro (no lugar da do Windows)
        [DataMember] public bool BarraTarefas { get; set; } = true;
        // com uma janela maximizada a frente, a barra sai e volta ao encostar o rato ao fundo do ecra
        [DataMember] public bool BarraEsconder { get; set; } = true;
        [DataMember] public bool BarraMedia { get; set; } = true;
        // apps fixadas na barra (da primeira vez copiam-se as da barra do Windows)
        [DataMember] public List<AppFixada> AppsBarra { get; set; } = new List<AppFixada>();
        [DataMember] public bool AppsBarraCopiadas { get; set; } = false;

        // Video na area de trabalho, atras dos icones
        [DataMember] public bool FundoAnimado { get; set; } = true;
        // caminho do video ("" = o buraco negro do Aro)
        [DataMember] public string FundoVideo { get; set; } = "";




        // Metodos:
        //------------------------------------------------------------------

        public static string Ficheiro
        {
            get
            {
                string pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aro");
                Directory.CreateDirectory(pasta);
                return Path.Combine(pasta, "definicoes.json");
            }
        }

        public static void Carregar()
        {
            try
            {
                if (File.Exists(Ficheiro))
                {
                    Definicoes lidas;
                    using (FileStream f = File.OpenRead(Ficheiro))
                    {
                        lidas = (Definicoes)new DataContractJsonSerializer(typeof(Definicoes)).ReadObject(f);
                    }
                    if (lidas != null)
                    {
                        if (lidas.AppsFixadas == null)
                        {
                            lidas.AppsFixadas = new List<AppFixada>();
                        }
                        if (lidas.AppsBarra == null)
                        {
                            lidas.AppsBarra = new List<AppFixada>();
                        }
                        Atual = lidas;
                    }
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Definicoes.Carregar");
                Atual = new Definicoes();
            }
            Atual.Corrigir();
        }

        // O leitor de JSON nao corre o construtor: os campos que faltam no ficheiro
        // ficavam vazios. Isto poe os valores predefinidos antes de ler.
        [OnDeserializing]
        private void AntesDeLer(StreamingContext contexto)
        {
            Definicoes padrao = new Definicoes();
            Versao = 0;
            Atalho = padrao.Atalho;
            AtrasoAbrir = padrao.AtrasoAbrir;
            UsarAltTab = null;
            Tamanho = padrao.Tamanho;
            Flexibilidade = padrao.Flexibilidade;
            Tema = padrao.Tema;
            Desfoque = padrao.Desfoque;
            Refracao = padrao.Refracao;
            Brilho = padrao.Brilho;
            EscurecerFundo = padrao.EscurecerFundo;
            Animacoes = padrao.Animacoes;
            VelocidadeAnimacao = padrao.VelocidadeAnimacao;
            MostrarPrevisoes = padrao.MostrarPrevisoes;
            MostrarMedia = padrao.MostrarMedia;
            IniciarComWindows = padrao.IniciarComWindows;
            AtualizarSozinho = padrao.AtualizarSozinho;
            PrimeiraVez = padrao.PrimeiraVez;
            AppsFixadas = new List<AppFixada>();
            BarraTarefas = padrao.BarraTarefas;
            BarraEsconder = padrao.BarraEsconder;
            BarraMedia = padrao.BarraMedia;
            AppsBarra = new List<AppFixada>();
            AppsBarraCopiadas = false;
            FundoAnimado = padrao.FundoAnimado;
            FundoVideo = padrao.FundoVideo;
        }

        // Garante que nenhum valor esta fora dos limites (ex.: alguem mexeu no json a mao)
        // e atualiza ficheiros da versao anterior.
        private void Corrigir()
        {
            if (Versao < 2)
            {
                // versao 1 -> 2: vidro novo e "iniciar com o Windows" ligado por defeito
                Versao = 2;
                IniciarComWindows = true;
                Tema = "Claro";
                Desfoque = 4;
                Refracao = 24;
                Brilho = 0.85;
                EscurecerFundo = 0.10;
                Tamanho = 1.0;
            }
            if (Versao < 3)
            {
                // versao 2 -> 3: volta a escolha do atalho (o Alt + Q fica como predefinido)
                Versao = 3;
                Atalho = UsarAltTab == true ? "AltTab" : "AltQ";
                AtrasoAbrir = 70;
            }
            UsarAltTab = null;
            if (EhAtalhoValido(Atalho) == false)
            {
                Atalho = "AltQ";
            }
            AtrasoAbrir = Util.Limitar(AtrasoAbrir, 0, 400);
            Tamanho = Util.Limitar(Tamanho, 0.6, 2.0);
            Flexibilidade = Util.Limitar(Flexibilidade, 0, 2);
            Desfoque = Util.Limitar(Desfoque, 0, 30);
            Refracao = Util.Limitar(Refracao, 0, 50);
            Brilho = Util.Limitar(Brilho, 0, 1.5);
            EscurecerFundo = Util.Limitar(EscurecerFundo, 0, 0.6);
            VelocidadeAnimacao = Util.Limitar(VelocidadeAnimacao, 0.4, 2.5);
            if ("Escuro".Equals(Tema) == false)
            {
                Tema = "Claro";
            }
        }

        public static bool EhAtalhoValido(string a)
        {
            return "AltQ".Equals(a) || "AltTab".Equals(a) || "CtrlAlt".Equals(a) || "CtrlWin".Equals(a) || "CtrlShift".Equals(a);
        }

        // true = Alt + Q ou Alt + Tab (o anel funciona como o Alt + Tab)
        public bool AtalhoComAlt
        {
            get { return "AltQ".Equals(Atalho) || "AltTab".Equals(Atalho); }
        }

        public void Guardar()
        {
            try
            {
                using (MemoryStream m = new MemoryStream())
                {
                    // com indentacao, para o ficheiro se ler bem
                    using (var escritor = JsonReaderWriterFactory.CreateJsonWriter(m, Encoding.UTF8, false, true))
                    {
                        new DataContractJsonSerializer(typeof(Definicoes)).WriteObject(escritor, this);
                        escritor.Flush();
                    }
                    File.WriteAllBytes(Ficheiro, m.ToArray());
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Definicoes.Guardar");
            }
        }

        // Guarda daqui a pouco (para nao escrever no disco a cada movimento de um slider)
        public static void GuardarDepois()
        {
            if (temporizadorGuardar == null)
            {
                temporizadorGuardar = new DispatcherTimer();
                temporizadorGuardar.Interval = TimeSpan.FromMilliseconds(400);
                temporizadorGuardar.Tick += (s, e) =>
                {
                    temporizadorGuardar.Stop();
                    Atual.Guardar();
                };
            }
            temporizadorGuardar.Stop();
            temporizadorGuardar.Start();
        }

        public static void AvisarMudanca()
        {
            Atual.Corrigir();
            GuardarDepois();
            if (Mudou != null)
            {
                Mudou();
            }
        }

        public static void Repor()
        {
            List<AppFixada> fixadas = Atual.AppsFixadas;
            List<AppFixada> fixadasBarra = Atual.AppsBarra;
            bool copiadas = Atual.AppsBarraCopiadas;
            bool iniciar = Atual.IniciarComWindows;
            Atual = new Definicoes();
            Atual.AppsFixadas = fixadas;
            Atual.AppsBarra = fixadasBarra;
            Atual.AppsBarraCopiadas = copiadas;
            Atual.IniciarComWindows = iniciar;
            Atual.Versao = 3;
            Atual.PrimeiraVez = false;
            AvisarMudanca();
        }




        //Apps fixadas
        //------------------------------------------------------------------

        public bool EstaFixada(string chave)
        {
            foreach (AppFixada a in AppsFixadas)
            {
                if (a.Chave != null && a.Chave.Equals(chave, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public void Fixar(AppFixada app)
        {
            if (EstaFixada(app.Chave) == false)
            {
                AppsFixadas.Add(app);
                AvisarMudanca();
            }
        }

        public void Desafixar(string chave)
        {
            AppsFixadas.RemoveAll(a => a.Chave != null && a.Chave.Equals(chave, StringComparison.OrdinalIgnoreCase));
            AvisarMudanca();
        }




        //Iniciar com o Windows (chave Run do registo)
        //------------------------------------------------------------------

        private const string ChaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static void AplicarIniciarComWindows(bool ligar)
        {
            try
            {
                using (RegistryKey chave = Registry.CurrentUser.OpenSubKey(ChaveRun, true))
                {
                    if (chave == null)
                    {
                        return;
                    }
                    if (ligar == true)
                    {
                        string exe = Util.CaminhoExe;
                        chave.SetValue("Aro", "\"" + exe + "\"");
                    }
                    else
                    {
                        chave.DeleteValue("Aro", false);
                    }
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "AplicarIniciarComWindows");
            }
        }
    }
}
