using System;
using System.IO;

namespace Aro
{
    // Guarda mensagens e erros num ficheiro de texto:
    // %LOCALAPPDATA%\Aro\registo.txt
    // Se alguma coisa falhar, e este ficheiro que diz porque.
    public static class Registo
    {
        private static readonly object trinco = new object();

        public static string Pasta
        {
            get
            {
                string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aro");
                Directory.CreateDirectory(p);
                return p;
            }
        }

        public static string Ficheiro
        {
            get { return Path.Combine(Pasta, "registo.txt"); }
        }

        public static void Escrever(string mensagem)
        {
            try
            {
                lock (trinco)
                {
                    string f = Ficheiro;
                    // nao deixar o ficheiro crescer para sempre
                    if (File.Exists(f) && new FileInfo(f).Length > 1024 * 1024)
                    {
                        File.Delete(f);
                    }
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + mensagem + Environment.NewLine);
                }
            }
            catch
            {
            }
        }

        public static void Erro(Exception ex, string onde)
        {
            Escrever("ERRO em " + onde + ": " + ex);
        }
    }
}
