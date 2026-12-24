using System;
using System.Collections.Generic;
using System.Windows;
using Aro.Janelas;
using Aro.Nativo;

namespace Aro.Interface
{
    // O que esta escolhido no anel e o que acontece quando se solta o Alt (ou se clica).
    //
    // Regras (iguais as do Alt + Tab):
    //  - Ao abrir, ja esta escolhida a app anterior (a que usaste antes da atual).
    //  - Q (ou setas, ou a roda do rato) muda a escolha.
    //  - O rato tambem escolhe, mas so quando se mexe por cima de alguma coisa.
    //    Se o rato sair de cima, a escolha fica onde estava.
    //  - Soltar o Alt (ou clicar) abre o que esta escolhido.
    public partial class JanelaAnel
    {
        private static readonly object MarcaMais = new object();

        private List<ItemAnel> itensAnel = new List<ItemAnel>();
        private List<GrupoApp> gruposExtra = new List<GrupoApp>();

        // o que vai abrir se soltares o Alt agora:
        // ItemAnel (app), CartaoPrevisao (janela), BotaoBarra ou ItemLinha
        private object alvoAtual = null;

        private object ultimoSobRato = null;
        private Point ratoUltimoFrame;

        // Depois do teclado (Q, setas) ou da roda, o rato fica "em pausa" ate se mexer a serio.
        // Antes: carregavas no Q, a escolha avancava, mas os cartoes da app nova (ou o anel a
        // mudar de forma) apareciam debaixo do rato parado e a escolha voltava para tras.
        private bool ratoEmPausa = false;
        private Point ratoNaPausa;




        //Itens do anel
        //------------------------------------------------------------------

        private void ConstruirItensAnel()
        {
            itensAnel = new List<ItemAnel>();
            gruposExtra = new List<GrupoApp>();

            // fixadas primeiro (sempre no mesmo sitio), depois as abertas por ordem de uso
            foreach (GrupoApp g in grupos)
            {
                g.Fixada = false;
            }
            List<GrupoApp> apps = new List<GrupoApp>();
            foreach (AppFixada af in Definicoes.Atual.AppsFixadas)
            {
                GrupoApp g = grupos.Find(x => string.Equals(x.Chave, af.Chave, StringComparison.OrdinalIgnoreCase));
                if (g == null)
                {
                    g = new GrupoApp();
                    g.Chave = af.Chave;
                    g.Nome = af.Nome;
                    g.Caminho = af.Caminho;
                    g.Aumid = af.Aumid;
                    g.Icone = Icones.JaCarregado(g);
                }
                if (apps.Contains(g) == false)
                {
                    g.Fixada = true;
                    apps.Add(g);
                }
            }
            foreach (GrupoApp g in grupos)
            {
                if (g.Fixada == false)
                {
                    apps.Add(g);
                }
            }

            // quantas cabem a volta do anel (cada icone precisa de ~50 DIP)
            double meio = (200 + 122) / 2.0 * s;
            int maximo = (int)Math.Floor(2 * Math.PI * meio / (50 * s));
            maximo = Util.Limitar(maximo, 6, 24);
            List<GrupoApp> visiveis = apps;
            if (apps.Count > maximo)
            {
                visiveis = apps.GetRange(0, maximo - 1);
                gruposExtra = apps.GetRange(maximo - 1, apps.Count - (maximo - 1));
            }

            foreach (GrupoApp g in visiveis)
            {
                ItemAnel item = new ItemAnel();
                item.Nome = g.Nome;
                item.Subtitulo = SubtituloDe(g);
                item.Icone = g.Icone;
                item.Glifo = Tema.IconeApp;
                item.Aberta = g.Aberta;
                item.NumeroJanelas = g.Janelas.Count;
                item.Dados = g;
                itensAnel.Add(item);
            }
            if (gruposExtra.Count > 0)
            {
                ItemAnel mais = new ItemAnel();
                mais.Nome = "Mais apps";
                mais.Subtitulo = gruposExtra.Count + " apps que nao couberam";
                mais.Glifo = Tema.IconeMais;
                mais.Dados = MarcaMais;
                itensAnel.Add(mais);
            }
        }

        private static string SubtituloDe(GrupoApp g)
        {
            if (g.Aberta == false)
            {
                return "Fixada · clicar para abrir";
            }
            return LimparTitulo(g.Janelas[0].Titulo, g.Nome);
        }

        // "(23) WhatsApp - Google Chrome" -> "(23) WhatsApp"
        private static string LimparTitulo(string titulo, string nomeApp)
        {
            if (string.IsNullOrEmpty(titulo))
            {
                return "";
            }
            string[] separadores = { " - ", " — ", " – " };
            foreach (string sep in separadores)
            {
                int i = titulo.LastIndexOf(sep, StringComparison.Ordinal);
                if (i > 0)
                {
                    string fim = titulo.Substring(i + sep.Length).Trim();
                    if (nomeApp != null && (nomeApp.IndexOf(fim, StringComparison.OrdinalIgnoreCase) >= 0
                        || fim.IndexOf(nomeApp, StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return titulo.Substring(0, i).Trim();
                    }
                }
            }
            if (nomeApp != null && titulo.Equals(nomeApp, StringComparison.OrdinalIgnoreCase))
            {
                return "";
            }
            return titulo;
        }

        // Indice do item que contem este grupo (ou do "Mais", se o grupo nao coube)
        private int IndiceDoGrupo(GrupoApp g)
        {
            for (int i = 0; i < itensAnel.Count; i++)
            {
                if (itensAnel[i].Dados == g)
                {
                    return i;
                }
            }
            if (gruposExtra.Contains(g) == true)
            {
                return itensAnel.Count - 1;
            }
            return -1;
        }

        // A app anterior (como o Alt + Tab). Com Shift: a mais antiga.
        private int IndiceInicial(bool paraTras)
        {
            if (itensAnel.Count == 0)
            {
                return -1;
            }
            IntPtr raizAnterior = janelaAnterior != IntPtr.Zero ? Win32.GetAncestor(janelaAnterior, Win32.GA_ROOTOWNER) : IntPtr.Zero;
            GrupoApp atual = null;
            foreach (GrupoApp g in grupos)
            {
                foreach (JanelaAberta j in g.Janelas)
                {
                    if (j.Hwnd == janelaAnterior || j.Hwnd == raizAnterior)
                    {
                        atual = g;
                    }
                }
            }

            List<GrupoApp> candidatos = new List<GrupoApp>();
            foreach (GrupoApp g in grupos)
            {
                if (g != atual && g.Aberta == true)
                {
                    candidatos.Add(g);
                }
            }
            if (candidatos.Count > 0)
            {
                GrupoApp escolhido = paraTras ? candidatos[candidatos.Count - 1] : candidatos[0];
                int i = IndiceDoGrupo(escolhido);
                if (i >= 0)
                {
                    return i;
                }
            }
            if (atual != null)
            {
                int i = IndiceDoGrupo(atual);
                if (i >= 0)
                {
                    return i;
                }
            }
            return 0;
        }




        //Rato
        //------------------------------------------------------------------

        // O que esta debaixo do rato (ou null)
        private object AlvoSobRato(Point m)
        {
            foreach (CartaoPrevisao c in cartoes)
            {
                if (c.Entrada.Valor > 0.3 && new Rect(c.Destino, new Size(c.Largura, c.Altura)).Contains(m))
                {
                    return c;
                }
            }
            foreach (ItemLinha l in itensLinha)
            {
                if (l.Entrada.Valor > 0.3 && (m - l.CentroFinal).Length <= l.Diametro / 2 + 4 * s)
                {
                    return l;
                }
            }
            foreach (BotaoBarra b in botoesBarra)
            {
                if (b.Area.IsEmpty == false && b.Area.Contains(m))
                {
                    return b;
                }
            }
            if (anel != null)
            {
                int i = anel.ItemNoPonto(m);
                if (i >= 0)
                {
                    return anel.Itens[i];
                }
            }
            return null;
        }

        // O rato so muda a escolha quando se mexe por cima de alguma coisa.
        // Com cartoes abertos, passar depressa por cima do anel (a caminho dos cartoes)
        // nao muda a app: so muda se parares ou passares devagar.
        private object pendenteRato = null;
        private double pendenteDesde = 0;

        private void AtualizarAlvoPeloRato(double dt)
        {
            double distancia = (rato - ratoUltimoFrame).Length;
            bool mexeu = distancia > 0.5;
            double velocidade = dt > 0 ? distancia / dt : 0;
            ratoUltimoFrame = rato;
            if (ratoAtivo == false)
            {
                return;
            }
            if (ratoEmPausa == true)
            {
                if ((rato - ratoNaPausa).Length < 10)
                {
                    return;
                }
                // mexeu o rato de proposito: volta a mandar
                ratoEmPausa = false;
                pendenteRato = null;
            }
            object sob = AlvoSobRato(rato);
            if (sob == null)
            {
                pendenteRato = null;
                ultimoSobRato = null;
                return;
            }
            ultimoSobRato = sob;
            if (mexeu == false && sob != pendenteRato)
            {
                // o rato esta parado: quem manda e o teclado
                // (mesmo que apareca outra coisa debaixo dele, por exemplo os cartoes)
                return;
            }
            if (sob == alvoAtual)
            {
                pendenteRato = null;
                return;
            }
            if (sob is ItemAnel && cartoes.Count > 0)
            {
                if (sob != pendenteRato)
                {
                    pendenteRato = sob;
                    pendenteDesde = tempoAberto;
                }
                if (velocidade > 260 && tempoAberto - pendenteDesde < 0.09)
                {
                    return;
                }
            }
            pendenteRato = null;
            escolhaFeita = true;
            MudarAlvo(sob);
        }




        //Mudar a escolha
        //------------------------------------------------------------------

        private void MudarAlvo(object novo)
        {
            if (novo == alvoAtual || anel == null)
            {
                return;
            }
            alvoAtual = novo;

            ItemAnel item = novo as ItemAnel;
            CartaoPrevisao cartao = novo as CartaoPrevisao;
            BotaoBarra botao = novo as BotaoBarra;
            ItemLinha linha = novo as ItemLinha;

            // anel: a bolha vai para a app escolhida (mais fraca se o escolhido e outra coisa)
            if (item != null)
            {
                anel.Selecionar(anel.Itens.IndexOf(item));
                anel.DestacarSelecao(true);
                anel.AtualizarCentro();
            }
            else
            {
                anel.DestacarSelecao(false);
            }

            // texto do centro
            if (cartao != null)
            {
                anel.DefinirSubtitulo(cartao.NovaJanela ? "Abrir uma janela nova" : LimparTitulo(cartao.Janela.Titulo, cartao.Grupo.Nome));
            }
            else if (botao != null || linha != null)
            {
                anel.DefinirSubtitulo(botao != null ? botao.Nome : linha.Nome);
            }

            foreach (CartaoPrevisao c in cartoes)
            {
                c.Hover.Alvo = c == novo ? 1 : 0;
            }
            foreach (ItemLinha l in itensLinha)
            {
                l.Escala.Alvo = l == novo ? 1.18 : 1;
            }

            // linha de ferramentas / mais apps
            bool querFerramentas = (botao != null && botao.Tipo == BotaoFerramentas) || (linha != null && tipoLinha == LinhaFerramentas);
            bool querMais = (item != null && item.Dados == MarcaMais) || (linha != null && tipoLinha == LinhaMais);
            if (querFerramentas == true && tipoLinha != LinhaFerramentas)
            {
                AbrirLinha(LinhaFerramentas, false);
            }
            else if (querMais == true && tipoLinha != LinhaMais)
            {
                AbrirLinha(LinhaMais, false);
            }
            else if (querFerramentas == false && querMais == false && linhaFixa == false && tipoLinha != LinhaNenhuma && botao == null)
            {
                FecharLinha();
            }
        }

        // Q / setas / roda: app seguinte ou anterior
        private void MoverSelecao(int direcao)
        {
            if (anel == null || anel.Itens.Count == 0)
            {
                return;
            }
            escolhaFeita = true;
            int n = anel.Itens.Count;
            int i = anel.Selecionado;
            if (i < 0)
            {
                i = direcao > 0 ? 0 : n - 1;
            }
            else
            {
                i = ((i + direcao) % n + n) % n;
            }
            MudarAlvo(anel.Itens[i]);
            PausarRato();
        }

        // o rato fica sem efeito ate se mexer outra vez (10 pontos)
        private void PausarRato()
        {
            ratoEmPausa = true;
            ratoNaPausa = rato;
            pendenteRato = null;
            ultimoSobRato = AlvoSobRato(rato);
        }

        // Cima / baixo: escolher uma janela entre os cartoes da app
        private void MoverJanela(int direcao)
        {
            escolhaFeita = true;
            if (cartoes.Count == 0)
            {
                ItemAnel app = anel != null ? anel.ItemSelecionado : null;
                if (app != null && app.Dados is GrupoApp)
                {
                    AbrirPrevisoes(app);
                }
                if (cartoes.Count == 0)
                {
                    return;
                }
                MudarAlvo(cartoes[0]);
                PausarRato();
                return;
            }
            int i = cartoes.IndexOf(alvoAtual as CartaoPrevisao);
            if (i < 0)
            {
                i = direcao > 0 ? 0 : cartoes.Count - 1;
            }
            else
            {
                i = Util.Limitar(i + direcao, 0, cartoes.Count - 1);
            }
            MudarAlvo(cartoes[i]);
            PausarRato();
        }

        // O anel fica aberto e passa a funcionar com cliques
        private void MudarParaFixo()
        {
            modo = ModoFixo;
            atalho.Segurando = false;
        }




        //Escolher (soltar o Alt ou clicar)
        //------------------------------------------------------------------

        private void Executar(object alvo, bool porSoltar)
        {
            if (modo == ModoFechado || aFechar == true)
            {
                return;
            }

            ItemAnel item = alvo as ItemAnel;
            if (item != null)
            {
                GrupoApp g = item.Dados as GrupoApp;
                if (g != null)
                {
                    if (g.Aberta == true)
                    {
                        FecharEAtivar(g.Janelas[0].Hwnd);
                    }
                    else
                    {
                        FazerEFechar(() => Acoes.Lancar(g));
                    }
                }
                else if (item.Dados == MarcaMais)
                {
                    MudarParaFixo();
                    AbrirLinha(LinhaMais, true);
                }
                return;
            }

            CartaoPrevisao c = alvo as CartaoPrevisao;
            if (c != null)
            {
                if (c.NovaJanela == true)
                {
                    GrupoApp g = c.Grupo;
                    FazerEFechar(() => Acoes.Lancar(g));
                }
                else
                {
                    FecharEAtivar(c.Janela.Hwnd);
                }
                return;
            }

            BotaoBarra b = alvo as BotaoBarra;
            if (b != null)
            {
                b.Acao(porSoltar);
                return;
            }

            ItemLinha l = alvo as ItemLinha;
            if (l != null)
            {
                if (l.Acao != null)
                {
                    l.Acao();
                }
                return;
            }

            // nada escolhido (nao ha janelas): soltar fecha
            if (porSoltar == true)
            {
                Esconder(true);
            }
        }
    }
}
