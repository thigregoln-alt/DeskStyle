using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Aro.Janelas;
using Aro.Nativo;

namespace Aro.Pesquisa
{
    public class EntradaApp
    {
        public string Nome;
        public string NomeSimples;   // minusculas e sem acentos, para comparar
        public string Analise;       // como abrir: shell:AppsFolder\<Analise>
    }

    public class Resultado
    {
        public const int TipoApp = 0;
        public const int TipoJanela = 1;
        public const int TipoConta = 2;
        public const int TipoWeb = 3;

        public int Tipo;
        public string Titulo;
        public string Subtitulo;
        public string Glifo;          // icone de texto quando nao ha imagem
        public string AnaliseApp;     // para carregar o icone da app
        public GrupoApp Grupo;        // para o icone de uma janela
        public JanelaAberta Janela;
        public string Valor;          // resultado da conta / texto da web
        public int Pontos;
    }

    // Lista de TODAS as apps instaladas (a mesma pasta que o menu Iniciar usa: "AppsFolder")
    // e a logica da pesquisa.
    public static class IndiceApps
    {
        private static List<EntradaApp> apps = new List<EntradaApp>();
        private static readonly object trinco = new object();
        private static DateTime ultimaAtualizacao = DateTime.MinValue;
        private static bool aAtualizar = false;




        // Metodos:
        //------------------------------------------------------------------

        public static void AtualizarEmFundo()
        {
            if (aAtualizar == true)
            {
                return;
            }
            aAtualizar = true;
            Thread t = new Thread(() =>
            {
                try
                {
                    List<EntradaApp> novas = LerPastaDeApps();
                    lock (trinco)
                    {
                        apps = novas;
                    }
                    ultimaAtualizacao = DateTime.Now;
                    Registo.Escrever("Indice de apps: " + novas.Count + " apps.");
                }
                catch (Exception ex)
                {
                    Registo.Erro(ex, "IndiceApps");
                }
                aAtualizar = false;
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        // Atualiza se a lista tiver mais de 10 minutos (podem ter instalado apps novas)
        public static void AtualizarSeAntigo()
        {
            if ((DateTime.Now - ultimaAtualizacao).TotalMinutes > 10)
            {
                AtualizarEmFundo();
            }
        }

        private static List<EntradaApp> LerPastaDeApps()
        {
            List<EntradaApp> lista = new List<EntradaApp>();
            HashSet<string> vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IShellItem pasta;
            if (Shell.SHGetKnownFolderItem(Shell.FOLDERID_AppsFolder, 0, IntPtr.Zero, Shell.IID_IShellItem, out pasta) != 0 || pasta == null)
            {
                return lista;
            }
            IntPtr ponteiro;
            pasta.BindToHandler(IntPtr.Zero, Shell.BHID_EnumItems, Shell.IID_IEnumShellItems, out ponteiro);
            IEnumShellItems enumerador = (IEnumShellItems)Marshal.GetObjectForIUnknown(ponteiro);
            Marshal.Release(ponteiro);

            IShellItem item;
            uint obtidos;
            while (enumerador.Next(1, out item, out obtidos) == 0 && obtidos == 1)
            {
                string nome = Shell.LerNome(item, Shell.SIGDN_NORMALDISPLAY);
                string analise = Shell.LerNome(item, Shell.SIGDN_PARENTRELATIVEPARSING);
                Marshal.ReleaseComObject(item);
                if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(analise))
                {
                    continue;
                }
                // tirar desinstaladores e coisas do genero
                string simples = Simplificar(nome);
                if (simples.Contains("uninstall") || simples.Contains("desinstalar"))
                {
                    continue;
                }
                if (vistos.Add(nome) == false)
                {
                    continue;
                }
                EntradaApp e = new EntradaApp();
                e.Nome = nome;
                e.NomeSimples = simples;
                e.Analise = analise;
                lista.Add(e);
            }
            Marshal.ReleaseComObject(enumerador);
            Marshal.ReleaseComObject(pasta);
            lista.Sort((a, b) => string.Compare(a.Nome, b.Nome, StringComparison.CurrentCultureIgnoreCase));
            return lista;
        }

        // "Explorador de Ficheiros" -> "explorador de ficheiros"; "Configurações" -> "configuracoes"
        public static string Simplificar(string texto)
        {
            if (texto == null)
            {
                return "";
            }
            string decomposto = texto.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(decomposto.Length);
            foreach (char c in decomposto)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        // Quanto o nome combina com o que foi escrito (maior = melhor, -1 = nao combina)
        public static int Pontuar(string nomeSimples, string pesquisa)
        {
            if (pesquisa.Length == 0)
            {
                return -1;
            }
            if (nomeSimples == pesquisa)
            {
                return 1000;
            }
            if (nomeSimples.StartsWith(pesquisa))
            {
                return 900 - nomeSimples.Length;
            }
            // inicio de uma palavra: "fich" -> "Explorador de Ficheiros"
            string[] palavras = nomeSimples.Split(new char[] { ' ', '-', '_', '.', '(' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string p in palavras)
            {
                if (p.StartsWith(pesquisa))
                {
                    return 750 - nomeSimples.Length;
                }
            }
            int pos = nomeSimples.IndexOf(pesquisa);
            if (pos >= 0)
            {
                return 550 - pos;
            }
            // iniciais: "vsc" -> "Visual Studio Code"
            if (pesquisa.Length >= 2 && pesquisa.Length <= palavras.Length)
            {
                StringBuilder iniciais = new StringBuilder();
                foreach (string p in palavras)
                {
                    iniciais.Append(p[0]);
                }
                if (iniciais.ToString().StartsWith(pesquisa))
                {
                    return 500;
                }
            }
            // letras pela ordem: "spfy" -> "spotify"
            int i = 0;
            int buracos = 0;
            int ultima = -1;
            for (int k = 0; k < nomeSimples.Length && i < pesquisa.Length; k++)
            {
                if (nomeSimples[k] == pesquisa[i])
                {
                    if (ultima >= 0 && k - ultima > 1)
                    {
                        buracos++;
                    }
                    ultima = k;
                    i++;
                }
            }
            if (i == pesquisa.Length && pesquisa.Length >= 3)
            {
                return 300 - buracos * 20 - nomeSimples.Length;
            }
            return -1;
        }

        public static List<Resultado> Procurar(string texto, List<GrupoApp> grupos)
        {
            List<Resultado> resultados = new List<Resultado>();
            string q = Simplificar(texto).Trim();
            if (q.Length == 0)
            {
                return resultados;
            }

            // 1) conta: "12*3+4"
            string conta = TentarConta(texto);
            if (conta != null)
            {
                Resultado r = new Resultado();
                r.Tipo = Resultado.TipoConta;
                r.Titulo = "= " + conta;
                r.Subtitulo = "Enter para copiar";
                r.Glifo = Tema.IconeCalculadora;
                r.Valor = conta;
                r.Pontos = 2000;
                resultados.Add(r);
            }

            // 2) janelas abertas (pelo titulo e pelo nome da app)
            if (grupos != null)
            {
                foreach (GrupoApp g in grupos)
                {
                    foreach (JanelaAberta j in g.Janelas)
                    {
                        int p = Math.Max(Pontuar(Simplificar(j.Titulo), q), Pontuar(Simplificar(g.Nome), q) - 60);
                        if (p > 0)
                        {
                            Resultado r = new Resultado();
                            r.Tipo = Resultado.TipoJanela;
                            r.Titulo = j.Titulo;
                            r.Subtitulo = "Janela aberta · " + g.Nome;
                            r.Grupo = g;
                            r.Janela = j;
                            r.Pontos = p - 5;
                            resultados.Add(r);
                        }
                    }
                }
            }

            // 3) apps instaladas
            List<EntradaApp> copia;
            lock (trinco)
            {
                copia = apps;
            }
            foreach (EntradaApp a in copia)
            {
                int p = Pontuar(a.NomeSimples, q);
                if (p > 0)
                {
                    Resultado r = new Resultado();
                    r.Tipo = Resultado.TipoApp;
                    r.Titulo = a.Nome;
                    r.Subtitulo = "App";
                    r.AnaliseApp = a.Analise;
                    r.Pontos = p;
                    resultados.Add(r);
                }
            }

            resultados.Sort((a, b) => b.Pontos.CompareTo(a.Pontos));
            if (resultados.Count > 7)
            {
                resultados.RemoveRange(7, resultados.Count - 7);
            }

            // 4) pesquisar na web (sempre no fim)
            Resultado web = new Resultado();
            web.Tipo = Resultado.TipoWeb;
            web.Titulo = "Pesquisar \"" + texto.Trim() + "\" na web";
            web.Subtitulo = "Abre no navegador";
            web.Glifo = Tema.IconeWeb;
            web.Valor = texto.Trim();
            resultados.Add(web);
            return resultados;
        }

        // Faz a conta se o texto for uma expressao (so numeros e + - * / ( ) , . %)
        public static string TentarConta(string texto)
        {
            string t = texto.Trim().Replace(" ", "");
            if (t.Length < 3)
            {
                return null;
            }
            if (Regex.IsMatch(t, @"^[0-9+\-*/().,%]+$") == false)
            {
                return null;
            }
            if (Regex.IsMatch(t, @"[0-9][+\-*/%]") == false)
            {
                return null;
            }
            try
            {
                t = t.Replace(",", ".");
                object v = new DataTable().Compute(t, null);
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    return null;
                }
                return Math.Round(d, 10).ToString("0.##########", CultureInfo.GetCultureInfo("pt-PT"));
            }
            catch
            {
                return null;
            }
        }
    }
}
