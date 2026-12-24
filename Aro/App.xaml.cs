using System;
using System.Runtime;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Aro.Barra;
using Aro.Fundo;
using Aro.Interface;
using Aro.Janelas;
using Aro.Media;
using Aro.Nativo;
using Aro.Pesquisa;
using Aro.Teclado;
using Aro.Vidro;

namespace Aro
{
    // Ponto de entrada do Aro. Nao tem janela principal: vive na bandeja
    // e fica a ouvir o atalho (Alt + Q, ou o que estiver escolhido).
    public partial class App : Application
    {
        private static Mutex mutexUnico;
        private static EventWaitHandle sinalAbrirDefinicoes;

        public static JanelaAnel Anel;
        public static AtalhoTeclado Atalho;
        public static Bandeja IconeBandeja;
        public static JanelaBarra Barra;
        private static JanelaDefinicoes janelaDefinicoes;




        // Arranque
        //------------------------------------------------------------------

        protected override void OnStartup(StartupEventArgs e)
        {
            // So pode haver um Aro aberto. Se abrirem outro, este avisa o primeiro
            // para mostrar as definicoes e fecha-se.
            bool novo;
            mutexUnico = new Mutex(true, "Local\\Aro_AltTabRadial", out novo);
            if (novo == false)
            {
                try
                {
                    EventWaitHandle.OpenExisting("Local\\Aro_AbrirDefinicoes").Set();
                }
                catch
                {
                }
                Shutdown();
                return;
            }

            base.OnStartup(e);
            Registo.Escrever("---- Aro a arrancar ----");
            this.DispatcherUnhandledException += AoErroNaoTratado;
            AppDomain.CurrentDomain.UnhandledException += (o, a) =>
            {
                Registo.Escrever("ERRO FATAL: " + a.ExceptionObject);
                BarraWindows.Mostrar();
            };
            // desligar ou reiniciar o PC: deixar a barra do Windows como estava
            this.SessionEnding += (o, a) => BarraWindows.Mostrar();
            PixelShader.InvalidPixelShaderEncountered += (o, a) =>
            {
                Registo.Escrever("A placa grafica rejeitou o shader do vidro. Vidro simples nas proximas aberturas.");
                EfeitoVidro.Disponivel = false;
            };

            Definicoes.Carregar();
            EfeitoVidro.PrepararShader();
            ControloMedia.Iniciar();
            IndiceApps.AtualizarEmFundo();
            Icones.Aquecer();

            Atalho = new AtalhoTeclado();
            Anel = new JanelaAnel(Atalho);
            Anel.Preparar();
            Atalho.Abrir += (paraTras) => Anel.AbrirPeloAtalho(paraTras);
            Atalho.Avancar += (paraTras) => Anel.AvancarPeloAtalho(paraTras);
            Atalho.Soltar += () => Anel.AoSoltarAtalho();
            Atalho.Cancelar += () => Anel.CancelarPeloAtalho();
            Atalho.OutraTecla += (vk, scan, estendida) => Anel.AoOutraTecla(vk, scan, estendida);
            Atalho.Instalar();

            CacheMiniaturas.Iniciar();

            // "Iniciar com o Windows" vem ligado: (re)escrever sempre o caminho do .exe
            // (assim continua a funcionar se o .exe mudar de pasta)
            Definicoes.AplicarIniciarComWindows(Definicoes.Atual.IniciarComWindows);

            IconeBandeja = new Bandeja();
            string atalhoLigado = Definicoes.Atual.Atalho;
            Definicoes.Mudou += () =>
            {
                IconeBandeja.AtualizarTexto();
                AplicarBarra();
                FundoAnimado.Aplicar();
                // mudou o atalho nas definicoes: desligar o antigo e ligar o novo
                if (atalhoLigado != Definicoes.Atual.Atalho)
                {
                    atalhoLigado = Definicoes.Atual.Atalho;
                    Atalho.Recomecar();
                }
            };

            AplicarBarra();
            FundoAnimado.Iniciar();

            // ouvir pedidos de outra copia do Aro
            sinalAbrirDefinicoes = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\Aro_AbrirDefinicoes");
            Thread ouvinte = new Thread(() =>
            {
                while (true)
                {
                    sinalAbrirDefinicoes.WaitOne();
                    Current.Dispatcher.BeginInvoke(new Action(() => AbrirDefinicoes()));
                }
            });
            ouvinte.IsBackground = true;
            ouvinte.Start();

            if (Definicoes.Atual.PrimeiraVez == true)
            {
                Definicoes.Atual.PrimeiraVez = false;
                Definicoes.Atual.Guardar();
                IconeBandeja.MostrarBalao("O Aro está ligado",
                    "Carrega em " + AtalhoTeclado.NomeAtalho() + " para abrir o anel. Podes mudar o atalho nas definições.");
                AbrirDefinicoes();
            }
            else
            {
                foreach (string arg in e.Args)
                {
                    if ("--definicoes".Equals(arg))
                    {
                        AbrirDefinicoes();
                    }
                    else if (Atualizador.ArgumentoAtualizado.Equals(arg))
                    {
                        IconeBandeja.MostrarBalao("O Aro foi atualizado", "Agora tens a versão " + Atualizador.Nome(Atualizador.VersaoAtual) + ".");
                    }
                }
            }
            Atualizador.DizerQueAbriu();
            Atualizador.Iniciar();

            // Pouco depois de arrancar (com o PC sossegado), abrir o anel uma vez sem aparecer:
            // assim o primeiro Alt + Q ja e tao rapido como os outros.
            DispatcherTimer aquecer = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
            aquecer.Interval = TimeSpan.FromSeconds(1.5);
            aquecer.Tick += (o, a) =>
            {
                aquecer.Stop();
                try
                {
                    Anel.Aquecer();
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "Aquecer");
                }
            };
            aquecer.Start();
        }

        // Liga ou desliga a barra de tarefas conforme as definicoes.
        // Se algo falhar, fica a barra do Windows (nunca ficar sem nenhuma).
        private static void AplicarBarra()
        {
            try
            {
                if (Definicoes.Atual.BarraTarefas == true && Barra == null)
                {
                    Barra = new JanelaBarra();
                    Barra.Ligar();
                }
                else if (Definicoes.Atual.BarraTarefas == false && Barra != null)
                {
                    JanelaBarra antiga = Barra;
                    Barra = null;
                    antiga.Desligar();
                }
                else if (Barra != null)
                {
                    Barra.AplicarDefinicoes();
                }
                else
                {
                    // desligada: se o Aro falhou da ultima vez, a do Windows pode ter ficado escondida
                    BarraWindows.Mostrar();
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "AplicarBarra");
                BarraWindows.Mostrar();
            }
        }

        public static void MudarBarra(bool ligar)
        {
            Definicoes.Atual.BarraTarefas = ligar;
            Definicoes.AvisarMudanca();
            if (janelaDefinicoes != null)
            {
                janelaDefinicoes.CarregarValores();
            }
        }

        public static void MudarFundo(bool ligar)
        {
            Definicoes.Atual.FundoAnimado = ligar;
            Definicoes.AvisarMudanca();
            if (janelaDefinicoes != null)
            {
                janelaDefinicoes.CarregarValores();
            }
        }

        // true = o Aro esta a ser usado (nao e altura de o reabrir)
        public static bool Ocupado
        {
            get { return janelaDefinicoes != null || (Anel != null && Anel.EstaAberto == true); }
        }

        // false com o ecra desligado, bloqueado ou o PC a dormir: nada deve animar
        public static bool EcraAtivo = true;
        public static event Action EcraAtivoMudou;

        public static void MudarEcraAtivo(bool ativo)
        {
            if (EcraAtivo == ativo)
            {
                return;
            }
            EcraAtivo = ativo;
            if (EcraAtivoMudou != null)
            {
                EcraAtivoMudou();
            }
        }

        // Devolve ao Windows a memoria que ja nao e precisa (fotos do ecra, janela de definicoes...).
        // So e chamado quando o anel esta fechado e o programa esta parado.
        public static void LimparMemoria()
        {
            try
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, true, true);
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "LimparMemoria");
            }
        }

        // Pede para devolver a memoria daqui a 30 segundos (se entretanto nada mudar).
        // Chamado quando o anel fecha e quando acabam as fotografias das janelas.
        private static DispatcherTimer temporizadorDevolver;
        public static void AgendarDevolverMemoria()
        {
            if (temporizadorDevolver == null)
            {
                temporizadorDevolver = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
                temporizadorDevolver.Interval = TimeSpan.FromSeconds(30);
                temporizadorDevolver.Tick += (o, e) =>
                {
                    temporizadorDevolver.Stop();
                    DevolverMemoriaAoWindows();
                };
            }
            temporizadorDevolver.Stop();
            temporizadorDevolver.Start();
        }

        // Tira da RAM tudo o que o Aro nao esta a usar (e o que faz o numero do Gestor de Tarefas
        // descer para poucos MB). Nada se perde: o Windows volta a carregar o que for preciso
        // quando o anel abrir (a primeira abertura depois disto pode demorar uns milissegundos a mais).
        public static void DevolverMemoriaAoWindows()
        {
            if (Ocupado == true)
            {
                return;
            }
            LimparMemoria();
            Win32.SetProcessWorkingSetSize(Win32.GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
        }

        private void AoErroNaoTratado(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // registar e continuar: um erro numa animacao nao deve fechar o programa todo
            Registo.Erro(e.Exception, "DispatcherUnhandledException");
            e.Handled = true;
            try
            {
                if (Anel != null && Anel.EstaAberto == true)
                {
                    Anel.Fechar(false, true);
                }
            }
            catch
            {
            }
        }




        // Acoes globais (usadas pela bandeja, pelo anel e pelas definicoes)
        //------------------------------------------------------------------

        public static void AbrirAnelFixo()
        {
            if (Anel != null)
            {
                Anel.AbrirFixo();
            }
        }

        // naBarra = abrir logo na pagina da barra de tarefas
        public static void AbrirDefinicoes(bool naBarra = false)
        {
            if (janelaDefinicoes == null)
            {
                janelaDefinicoes = new JanelaDefinicoes();
                janelaDefinicoes.Closed += (o, e) =>
                {
                    janelaDefinicoes = null;
                    // a janela tinha o papel de parede e a pre-visualizacao em memoria
                    DispatcherTimer t = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
                    t.Interval = TimeSpan.FromSeconds(1);
                    t.Tick += (o2, e2) =>
                    {
                        t.Stop();
                        if (Anel == null || Anel.EstaAberto == false)
                        {
                            DevolverMemoriaAoWindows();
                        }
                    };
                    t.Start();
                };
                janelaDefinicoes.Show();
            }
            if (naBarra == true)
            {
                janelaDefinicoes.MostrarPaginaBarra();
            }
            if (janelaDefinicoes.WindowState == WindowState.Minimized)
            {
                janelaDefinicoes.WindowState = WindowState.Normal;
            }
            janelaDefinicoes.Activate();
            // garantir que fica a frente das outras janelas (o Windows as vezes abre-a por tras)
            Acoes.ForcarFrente(new WindowInteropHelper(janelaDefinicoes).Handle);
        }

        public static void Sair()
        {
            try
            {
                if (Barra != null)
                {
                    Barra.Desligar();
                    Barra = null;
                }
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "Sair (barra)");
                BarraWindows.Mostrar();
            }
            FundoAnimado.Parar();
            try
            {
                Definicoes.Atual.Guardar();
                if (Atalho != null)
                {
                    Atalho.Remover();
                }
                if (IconeBandeja != null)
                {
                    IconeBandeja.Dispose();
                }
            }
            catch
            {
            }
            try
            {
                CacheMiniaturas.Parar();
                if (Anel != null)
                {
                    Anel.PodeFechar = true;
                }
            }
            catch
            {
            }
            Registo.Escrever("---- Aro fechado ----");
            // (a versao nova so abre se ja nao houver outro Aro)
            mutexUnico.Dispose();
            Current.Shutdown();
        }
    }
}
