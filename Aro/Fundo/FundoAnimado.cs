using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Aro.Fundo
{
    // O fundo animado do Aro: escolhe o video (o buraco negro, ou um do utilizador), vai busca-lo
    // da primeira vez e entrega-o ao LeitorFundo. Tudo aqui corre na thread da interface.
    public static class FundoAnimado
    {
        // Os videos do Aro sao grandes demais para irem dentro do Aro.exe. Estao publicados
        // na release "fundos" (o compilar.yml poe la o que estiver na pasta Fundos).
        private const string Endereco = "https://github.com/thigregoln-alt/DeskStyle/releases/download/fundos/";

        private class VideoAro
        {
            public string Nome;
            public string Soma;         // SHA-256, para confirmar que chegou inteiro
        }

        // Quem mudar um destes videos tem de lhe dar outro nome
        private static readonly VideoAro BuracoNegro4k = new VideoAro
        {
            Nome = "buraco-negro-4k.mp4",
            Soma = "56a628b4ff2af7901b8ece22abbfdb7ccd11397962a1cd0869438a1bfb3bb17a"
        };
        private static readonly VideoAro BuracoNegroHd = new VideoAro
        {
            Nome = "buraco-negro-1080p.mp4",
            Soma = "388f226e1fe47007a5434f3b1ab0b817f83847872fdd420214a57ec92ad81c2b"
        };

        private static LeitorFundo leitor;
        private static bool aDescarregar = false;
        private static DispatcherTimer tentarDepois;

        // O que mostrar nas definicoes
        public static string Estado = "Desligado";
        // true = parou por causa de um problema e vale a pena mostrar "Tentar de novo"
        public static bool PodeTentar = false;
        public static event Action Mudou;




        // Metodos:
        //------------------------------------------------------------------

        private static string Pasta
        {
            get
            {
                string p = Path.Combine(Registo.Pasta, "fundos");
                Directory.CreateDirectory(p);
                return p;
            }
        }

        public static void Iniciar()
        {
            App.EcraAtivoMudou += () =>
            {
                if (leitor != null)
                {
                    leitor.MudarEcra(App.EcraAtivo);
                }
            };
            Aplicar();
        }

        // Poe o fundo como esta nas definicoes. Chamado sempre que alguma coisa muda.
        public static void Aplicar()
        {
            try
            {
                string video = Definicoes.Atual.FundoAnimado == true ? VideoEscolhido() : null;
                if (video != null && leitor != null && video.Equals(leitor.Ficheiro, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                Parar();
                if (Definicoes.Atual.FundoAnimado == false)
                {
                    MudarEstado("Desligado");
                    return;
                }
                if (video == null)
                {
                    return;
                }
                MudarEstado("A abrir o vídeo...");
                LeitorFundo novo = null;
                novo = new LeitorFundo(video, (texto, problema) =>
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        // (um leitor antigo pode ainda estar a despedir-se)
                        if (leitor == novo)
                        {
                            MudarEstado(texto, problema);
                        }
                    }));
                });
                leitor = novo;
                leitor.Ligar(App.EcraAtivo);
            }
            catch (Exception ex)
            {
                Registo.Erro(ex, "FundoAnimado.Aplicar");
                MudarEstado("Não foi possível ligar o fundo. Vê o registo em Sobre", true);
            }
        }

        public static void Parar()
        {
            if (leitor != null)
            {
                LeitorFundo antigo = leitor;
                leitor = null;
                antigo.Desligar();
            }
        }

        // Botao "Tentar de novo"
        public static void Recomecar()
        {
            Parar();
            Aplicar();
        }

        private static void MudarEstado(string texto, bool problema = false)
        {
            PodeTentar = problema;
            Estado = texto;
            if (Mudou != null)
            {
                Mudou();
            }
        }

        // Caminho do video a tocar. null = ainda nao ha (o MudarEstado ja disse porque)
        private static string VideoEscolhido()
        {
            string dele = Definicoes.Atual.FundoVideo;
            if (string.IsNullOrEmpty(dele) == false)
            {
                if (File.Exists(dele) == true)
                {
                    return dele;
                }
                Parar();
                MudarEstado("Não encontro o vídeo \"" + Path.GetFileName(dele) + "\". Escolhe outro");
                return null;
            }

            VideoAro v = VideoParaEsteEcra();
            string caminho = Path.Combine(Pasta, v.Nome);
            if (File.Exists(caminho) == true)
            {
                return caminho;
            }
            Descarregar(v);
            return null;
        }

        // 4K so para quem tem um ecra maior do que Full HD: nos outros nao se via a diferenca
        private static VideoAro VideoParaEsteEcra()
        {
            foreach (Nativo.Win32.RECT m in AreaTrabalho.Monitores())
            {
                if (m.Largura > 2000 || m.Altura > 1200)
                {
                    return BuracoNegro4k;
                }
            }
            return BuracoNegroHd;
        }




        //Descarregar (noutra thread)
        //------------------------------------------------------------------

        private static void Descarregar(VideoAro v)
        {
            if (aDescarregar == true)
            {
                return;
            }
            aDescarregar = true;
            MudarEstado("A descarregar o buraco negro...");
            string destino = Path.Combine(Pasta, v.Nome);
            Thread t = new Thread(() =>
            {
                string erro = null;
                try
                {
                    DescarregarEmFundo(v, destino);
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "FundoAnimado.Descarregar");
                    erro = ex is WebException ? "Não foi possível descarregar o fundo. O Aro volta a tentar daqui a pouco"
                        : "O fundo não chegou inteiro. O Aro volta a tentar daqui a pouco";
                }
                Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    aDescarregar = false;
                    if (erro == null)
                    {
                        Aplicar();
                    }
                    else if (Definicoes.Atual.FundoAnimado == true && string.IsNullOrEmpty(Definicoes.Atual.FundoVideo) == true)
                    {
                        MudarEstado(erro, true);
                        TentarDepois();
                    }
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        private static void TentarDepois()
        {
            if (tentarDepois == null)
            {
                tentarDepois = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
                tentarDepois.Interval = TimeSpan.FromMinutes(5);
                tentarDepois.Tick += (o, e) =>
                {
                    tentarDepois.Stop();
                    Aplicar();
                };
            }
            tentarDepois.Stop();
            tentarDepois.Start();
        }

        private static void DescarregarEmFundo(VideoAro v, string destino)
        {
            string parte = destino + ".parte";
            HttpWebRequest pedido = (HttpWebRequest)WebRequest.Create(Endereco + v.Nome);
            pedido.UserAgent = "Aro";
            pedido.Timeout = 20000;
            pedido.ReadWriteTimeout = 30000;
            string soma;
            using (SHA256 sha = SHA256.Create())
            {
                using (WebResponse resposta = pedido.GetResponse())
                using (Stream s = resposta.GetResponseStream())
                using (FileStream f = File.Create(parte))
                {
                    byte[] pedaco = new byte[64 * 1024];
                    long total = resposta.ContentLength;
                    long lido = 0;
                    int ultimo = -1;
                    int n;
                    while ((n = s.Read(pedaco, 0, pedaco.Length)) > 0)
                    {
                        f.Write(pedaco, 0, n);
                        sha.TransformBlock(pedaco, 0, n, null, 0);
                        lido += n;
                        int agora = total > 0 ? (int)(lido * 100 / total) : 0;
                        if (agora != ultimo)
                        {
                            ultimo = agora;
                            Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (aDescarregar == true && leitor == null && Definicoes.Atual.FundoAnimado == true)
                                {
                                    MudarEstado("A descarregar o buraco negro... " + agora + "%");
                                }
                            }));
                        }
                    }
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                soma = BitConverter.ToString(sha.Hash).Replace("-", "");
            }
            if (v.Soma.Equals(soma, StringComparison.OrdinalIgnoreCase) == false)
            {
                File.Delete(parte);
                throw new InvalidDataException("o video " + v.Nome + " nao bate certo");
            }
            File.Delete(destino);
            File.Move(parte, destino);
            Registo.Escrever("Fundo " + v.Nome + " descarregado");
        }
    }
}
