# Aro

Um seletor de janelas (como o Alt + Tab) em forma de anel de vidro, com o efeito "liquid glass" da Apple.

Carrega em **Alt + Q**: aparece no meio do ecrã um anel de vidro com as tuas apps, já com a app anterior escolhida. Com o Alt seguro, **Q** passa para a seguinte. Solta o Alt e essa janela vem para a frente. O rato também escolhe, ao mesmo tempo.

O atalho pode ser mudado nas definições: **Alt + Q**, **Alt + Tab**, **Ctrl + Alt**, **Ctrl + Win** ou **Ctrl + Shift**.

Traz também uma **barra de tarefas** própria, do mesmo vidro, no lugar da do Windows, e um **fundo animado** na área de trabalho.

## O que faz

- **Funciona como o Alt + Tab**: Alt + Q abre, Q avança (Shift + Q recua), soltar o Alt abre a app. Um toque rápido troca para a app anterior sem o anel chegar a aparecer.
- **Escolha do atalho**: Alt + Q, Alt + Tab, ou segurar Ctrl + Alt / Ctrl + Win / Ctrl + Shift, apontar com o rato e soltar (como na primeira versão).
- **Rato e teclado juntos**: passar o rato por cima de uma app escolhe-a. Se o rato sair, a escolha fica onde estava.
- **Vidro líquido**: o vidro do anel é transparente, com refração (como um tubo de vidro), reflexos, brilho nas bordas, profundidade e desfoque. A bolha de seleção funde-se com o anel como um líquido, e o anel "engorda" para o lado da app escolhida (opção **Flexibilidade**).
- **Pré-visualizações reais**: para cada app aparecem cartões com as janelas dela. Janelas visíveis aparecem ao vivo. As minimizadas mostram a última imagem guardada.
- **Fechar sem escolher**: Esc ou clicar fora.
- **Barra por baixo do anel**: Pesquisar, Ferramentas, Personalizar e a música que está a tocar.
- **Barra de tarefas de vidro**: curta, ao centro e colada ao fundo do ecrã. Tem o Iniciar, as apps (fixadas e abertas), a música, os ícones escondidos, a rede e o volume, a data e a hora e as notificações. O que está por trás passa pelo vidro ao vivo. Ao passar o rato, uma bolha de vidro desliza de item para item e aparece uma etiqueta por cima. Esconde-se com janelas maximizadas e volta quando encostas o rato ao fundo do ecrã.
- **Fundo animado**: um buraco negro em 4K (ou um vídeo teu) atrás dos ícones, em todos os monitores. Toca sem som, na placa gráfica, e pausa sozinho quando não se vê: janela maximizada, jogo, ecrã desligado ou poupança de bateria.
- **Pesquisa**: apps instaladas, janelas abertas, contas (`12*8+3`) e pesquisa na web.
- **Ferramentas**: calculadora, relógio/temporizador, histórico da área de transferência, captura de ecrã, conta-gotas, lupa, microfone, emojis, gestor de tarefas, terminal, explorador, definições e bloquear o PC.
- **Apps fixadas**: ficam sempre no mesmo sítio do anel, mesmo fechadas.
- **Definições** com pré-visualização ao vivo (sobre o teu papel de parede): tamanho, flexibilidade, vidro claro ou fumado, desfoque, refração, brilho, atalho, etc.
- **Leve**: o `Aro.exe` tem poucas centenas de KB. Abre em poucos milissegundos (a foto do ecrã é tirada em paralelo, o anel é "aquecido" quando o programa arranca). Com o anel fechado não corre nada e, pouco depois de fechar, devolve a memória ao Windows.
- **Não se perde**: continua a funcionar depois de bloquear o ecrã, de o ecrã desligar ou de o PC dormir. Se o anel ficar tapado ou sem o foco, fecha-se sozinho.
- **Atualiza-se sozinho**: quando sai uma versão nova, descarrega-a e muda para ela com o PC parado. Se a nova não abrir bem, volta à anterior. Desliga-se em Definições → Sobre.
- **Inicia com o Windows** (já vem ligado).

## Descarregar

A versão mais recente está em [Releases](https://github.com/thigregoln-alt/DeskStyle/releases): descarrega o `Aro.exe` e abre (não precisa de instalar nada: usa o .NET Framework 4.8, que já vem com o Windows 10 e 11). Só é preciso fazer isto uma vez: a partir daí o Aro atualiza-se sozinho.

O Windows pode mostrar "O Windows protegeu o computador", porque o `.exe` não está assinado. Carrega em **Mais informações → Executar mesmo assim**.

## Como compilar

Precisas de:
- Windows 10 (1809 ou mais recente) ou Windows 11
- [Visual Studio 2022](https://visualstudio.microsoft.com/) com a carga de trabalho **".NET desktop development"** (já traz o .NET Framework 4.8)

Depois:
1. Abre o `Aro.sln` no Visual Studio.
2. Carrega em **F5**.

Também dá pela linha de comandos, na "Developer PowerShell for VS", dentro da pasta do repositório:

```
msbuild Aro/Aro.csproj -restore -p:Configuration=Release
```

O `.exe` fica em `Aro\bin\Release\net48\Aro.exe`.

O Aro não tem janela principal: fica na bandeja do sistema (ao pé do relógio). Da primeira vez abre a janela de personalização.

## Como usar

| O quê | Como |
|---|---|
| Abrir | **Alt + Q** (ou o atalho escolhido nas definições) |
| Passar para a app seguinte / anterior | Com o Alt seguro: **Q** / **Shift + Q** (ou setas, ou a roda do rato) |
| Escolher com o rato | Passar por cima da app |
| Escolher uma janela da app | Rato por cima do cartão, ou setas **cima / baixo** |
| Abrir o que está escolhido | Soltar o **Alt** (ou clicar) |
| Fechar sem escolher nada | **Esc** ou clicar fora do anel |
| Pesquisar / ferramentas | Botões por baixo do anel (ou, com o anel aberto pelo ícone da bandeja, começar a escrever) |
| Fixar / desafixar app | Botão direito na app |
| Fechar uma janela | Botão do meio no cartão dela |
| Fixar / desafixar uma app na barra | Botão direito na app |
| Ligar, desligar ou trocar o fundo animado | Definições, página **Fundo animado** (ou o ícone da bandeja, para ligar e desligar) |
| Voltar à barra do Windows | Botão direito na barra, ou no ícone da bandeja, ou nas definições |

## Como funciona (por dentro)

```
Aro/
├── Programa.cs            onde o programa começa (o Aro, ou o ajudante que repõe a barra do Windows)
├── App.xaml.cs            arranque, instância única, liga tudo
├── Atualizador.cs         procura, descarrega e instala as versões novas
├── Definicoes.cs          definições (guardadas em JSON)
├── Bandeja.cs             ícone na bandeja do sistema (feito com o Shell_NotifyIcon, sem WinForms)
├── Teclado/
│   └── AtalhoTeclado.cs   o atalho: Alt + Q registado no Windows, os outros com hook do teclado
├── Janelas/
│   ├── ListaJanelas.cs    lista as janelas (as mesmas do Alt + Tab) e junta-as por app
│   ├── Icones.cs          ícones grandes das apps
│   ├── CacheMiniaturas.cs última imagem de cada janela (para as minimizadas)
│   └── Acoes.cs           trazer janelas para a frente, abrir apps, fechar
├── Barra/
│   ├── JanelaBarra*.cs    a barra de tarefas (núcleo, itens, rato, janelas)
│   ├── BarraWindows.cs    esconde a barra do Windows e volta sempre a pô-la
│   ├── EstadoSistema.cs   rede, volume e bateria
│   ├── EtiquetaBarra.cs   a etiqueta por cima do item com o rato
│   └── MenuBarra.cs       os menus do botão direito
├── Fundo/
│   ├── FundoAnimado.cs    escolhe o vídeo e descarrega-o da primeira vez
│   ├── LeitorFundo.cs     a janela atrás dos ícones e quando toca ou pausa
│   ├── MotorVideo.cs      o leitor de vídeo do Windows (Media Foundation) na placa gráfica
│   └── AreaTrabalho.cs    onde fica o papel de parede em cada versão do Windows
├── Vidro/
│   ├── FundoVivo.cs       o que está atrás da barra, ao vivo
│   ├── Barra.hlsl         o shader do vidro da barra
│   ├── CapturaEcra.cs     "fotografia" do ecrã antes do anel aparecer
│   ├── Vidro.hlsl         o shader do vidro (refração, brilho, sombra)
│   ├── EfeitoVidro.cs     liga o shader ao WPF
│   └── PainelVidro.cs     painel com fundo de vidro (usado em tudo)
├── Animacao/Mola.cs       a física de mola das animações
├── Media/ControloMedia.cs a música que está a tocar
├── Pesquisa/IndiceApps.cs lista de apps instaladas e a lógica da pesquisa
├── Nativo/                funções do Windows (Win32, Shell, áudio, compilador de shaders)
└── Interface/
    ├── AnelVisual.cs      o anel de vidro (ícones, bolha líquida, texto do centro)
    ├── JanelaAnel*.cs     a janela do anel (núcleo, seleção, pré-visualizações, barra, pesquisa, extras)
    └── JanelaDefinicoes   a janela de definições (páginas Aparência, Atalho, Comportamento, Barra de tarefas, Fundo animado, Sobre)
```

As ideias principais:

1. **O atalho**: o Alt + Q é registado no próprio Windows (`RegisterHotKey`). Assim não gasta nada enquanto espera, continua a funcionar depois de bloquear o ecrã ou de o PC dormir, e o Windows deixa o anel vir para a frente. O AltGr + Q (o "@" do teclado português) não é apanhado, porque para o Windows é Ctrl + Alt + Q. Os outros atalhos (Alt + Tab e os de Ctrl) precisam de um *hook* de teclado (`SetWindowsHookEx`), que é reposto sozinho depois de desbloquear o ecrã, de o ecrã voltar a ligar ou de o PC acordar.
2. **A janela do anel** ocupa o monitor inteiro e mostra uma fotografia do ecrã tirada mesmo antes de aparecer, por isso parece transparente. Fica sempre criada mas escondida pelo DWM (*cloak*), e assim abre na hora e sem piscar. A fotografia é tirada numa thread à parte enquanto o anel é montado, e a versão desfocada é feita numa imagem 4x mais pequena (fica igual e é muito mais rápido).
3. **O vidro**: cada peça de vidro usa como fundo o pedaço da fotografia que está por trás dela, e por cima corre o shader `Vidro.hlsl`. O shader calcula a forma (com a bolha fundida no anel), entorta o fundo como uma lente, separa um pouco as cores nas bordas e junta os reflexos, o brilho e a sombra. É compilado quando o programa abre com o `d3dcompiler_47.dll`, que já vem com o Windows.
4. **As pré-visualizações** ao vivo são do próprio Windows (`DwmRegisterThumbnail`). Para as janelas minimizadas, o Aro vai guardando uma imagem pequena (em JPEG) de cada janela enquanto ela está visível (`PrintWindow`, numa thread à parte, só quando mudas de janela).
5. **As animações** não usam tempos fixos: cada valor (tamanho, ângulo da bolha, posição) é uma mola que corre atrás do alvo, por isso tudo responde de forma natural mesmo a meio de uma animação.
6. **A barra de tarefas** fotografa só a tira do ecrã que tem por trás, até 30 vezes por segundo quando há movimento e 4 quando está tudo parado. Para não se ver a si própria no vidro, pede ao Windows para ficar fora das capturas de ecrã.
7. **A barra do Windows** é só escondida. Volta quando se desliga a do Aro, quando se sai ou quando a sessão termina. Um segundo `Aro.exe`, parado, fica à espera: se o Aro falhar ou for fechado à força, é ele que a repõe.
8. **As atualizações**: cada mudança na branch `main` é compilada pelo GitHub e publicada em Releases, "atual", com um `versao.txt` (número e SHA-256). O Aro lê esse ficheiro 30 segundos depois de abrir e de 6 em 6 horas. A versão antiga só se vai embora depois de a nova dizer que abriu.
9. **O fundo animado** é uma janela do Aro posta dentro da área de trabalho, entre o papel de parede e os ícones. O papel de parede do Windows nunca é mudado: ao desligar, volta logo. Ao fim de um minuto em pausa, o vídeo sai da memória. Os vídeos do Aro estão na pasta `Fundos` e em Releases, "fundos": o Aro descarrega o de 4K ou o de 1080p, conforme o ecrã.
10. **Antes de publicar**, o GitHub abre o Aro num Windows a sério e confirma que o fundo toca (`.github/testar.ps1`). Se falhar, essa versão não sai.

## Ficheiros do utilizador

- Definições: `%APPDATA%\Aro\definicoes.json`
- Vídeos do fundo: `%LOCALAPPDATA%\Aro\fundos`
- Registo de erros: `%LOCALAPPDATA%\Aro\registo.txt` (há um botão "Abrir o registo" na personalização)

Se algo correr mal, o registo diz o que foi.

## Limitações conhecidas

- O fundo do vidro é uma fotografia tirada quando o anel abre. Se estiver um vídeo a tocar por trás, fica parado enquanto o anel está aberto.
- Com uma janela de administrador à frente (ex.: Gestor de Tarefas), o Windows não deixa programas normais verem o teclado: o Alt + Q funciona, mas os atalhos com hook (Alt + Tab e os de Ctrl) não, até mudares de janela.
- O Gestor de Tarefas com "Sempre por cima" fica numa camada do Windows acima de todos os programas normais. Se ele estiver no meio do ecrã, o anel fica por baixo dele: nesse caso o anel fecha-se sozinho (em vez de ficar aberto escondido).
- Uma janela que já estava minimizada antes de o Aro abrir ainda não tem imagem guardada: mostra o ícone até a voltares a usar.
- Se a placa gráfica não suportar o shader (ou estiveres numa área de trabalho remota), o Aro usa um vidro mais simples.
- A barra de tarefas do Aro não aparece em capturas de ecrã nem em gravações, e só existe no monitor principal.
- O fundo animado abre os vídeos que o Windows sabe abrir. MP4 (H.264) funciona sempre; alguns MKV, WebM e HEVC precisam de uma extensão da Microsoft Store.
- A barra de tarefas não mostra o idioma do teclado (Win + Espaço continua a trocá-lo).
- As apps da Microsoft Store fixadas na barra do Windows não são copiadas para a do Aro: fixa-as com o botão direito.
