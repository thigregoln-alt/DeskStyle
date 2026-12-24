// =====================================================================
//  Vidro.hlsl  -  vidro liquido (estilo Apple) para o Aro
//  Pixel shader 3.0. E compilado quando o programa abre.
//
//  O que faz, pixel a pixel:
//   1. Forma: retangulo arredondado ou anel. O anel pode "engordar" para o lado
//      da selecao (Liquido.xy) e fundir-se com a bolha de selecao (Bolha) como
//      se fosse liquido (Liquido.z = suavidade da fusao).
//   2. Refracao: o vidro e como um tubo; perto das bordas o fundo entorta.
//   3. Lente: dentro da bolha o fundo fica um pouco ampliado.
//   4. Cor: dispersao (arco-iris leve), saturacao, tinta e nevoa leitosa.
//   5. Luz: linha fina brilhante na borda, brilho largo (fresnel),
//      reflexo mais forte em cima a esquerda, brilho suave na metade de cima.
//   6. Sombra suave por baixo.
// =====================================================================

sampler2D Entrada : register(s0);

float2 Tamanho      : register(c0);   // tamanho do elemento em DIP (ja inclui a margem)
float  Forma        : register(c1);   // 0 = retangulo arredondado, 1 = anel
float  Raio         : register(c2);   // raio dos cantos (retangulo)
float  RaioInterior : register(c3);   // raio do buraco (anel)
float  Refracao     : register(c4);   // quanto o fundo entorta (DIP)
float  Borda        : register(c5);   // largura da zona curva do vidro (DIP)
float  Brilho       : register(c6);   // forca dos brilhos
float4 Tinta        : register(c7);   // cor por cima (rgb) e quantidade (a)
float  Saturacao    : register(c8);   // 1 = normal
float  Dispersao    : register(c9);   // separacao das cores na refracao
float  Margem       : register(c10);  // espaco a volta da forma (para a sombra)
float  Sombra       : register(c11);  // forca da sombra
float4 Bolha        : register(c12);  // xy = centro da bolha (DIP, a partir do meio), z = raio (0 = sem bolha)
float4 Liquido      : register(c13);  // xy = quanto o anel engorda para o lado da bolha, z = suavidade da fusao, w = nevoa
float  Lente        : register(c14);  // ampliacao dentro da bolha (0 a 0.3)


// Uniao suave: junta duas formas como gotas de agua
float uniaoSuave(float a, float b, float k)
{
    float h = max(k - abs(a - b), 0.0) / max(k, 0.0001);
    return min(a, b) - h * h * k * 0.25;
}

// Distancia a forma base (negativa dentro)
float distanciaBase(float2 p)
{
    float2 meio = Tamanho * 0.5 - Margem;
    if (Forma < 0.5)
    {
        float r = min(Raio, min(meio.x, meio.y));
        float2 q = abs(p) - meio + r;
        return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
    }
    // anel: o circulo de fora vai para o lado da selecao e o buraco para o lado contrario
    float externo = min(meio.x, meio.y);
    float2 u = Liquido.xy;
    float fora = length(p - u) - (externo - length(u));
    float buraco = length(p + u * 0.8) - RaioInterior;
    return max(fora, -buraco);
}

float distanciaBolha(float2 p)
{
    return length(p - Bolha.xy) - Bolha.z;
}

float distanciaForma(float2 p)
{
    float d = distanciaBase(p);
    if (Bolha.z > 0.5)
    {
        d = uniaoSuave(d, distanciaBolha(p), Liquido.z);
    }
    return d;
}


float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - 0.5) * Tamanho;
    float d = distanciaForma(p);
    float alfa = saturate(0.5 - d);

    // direcao "para fora" da borda (diferencas finitas)
    float gx = distanciaForma(p + float2(1.0, 0.0)) - d;
    float gy = distanciaForma(p + float2(0.0, 1.0)) - d;
    float2 n = normalize(float2(gx, gy) + 0.00001);

    // ---- refracao (perfil de tubo: plano no meio, curvo na borda) ----
    float dentro = max(-d, 0.0);
    float x = saturate(dentro / max(Borda, 0.001));
    float umMenosX = 1.0 - x;
    float curva = 1.0 - sqrt(saturate(1.0 - umMenosX * umMenosX));
    float2 desvio = -n * curva * Refracao;

    // ---- lente dentro da bolha ----
    float db = 1000.0;
    float mascara = 0.0;
    if (Bolha.z > 0.5)
    {
        db = distanciaBolha(p);
        mascara = saturate(0.5 - db / 3.0);
        desvio -= (p - Bolha.xy) * Lente * mascara;
    }

    float2 duv = desvio / Tamanho;
    float3 cor;
    cor.r = tex2D(Entrada, uv + duv * (1.0 + Dispersao)).r;
    cor.g = tex2D(Entrada, uv + duv).g;
    cor.b = tex2D(Entrada, uv + duv * (1.0 - Dispersao)).b;

    // ---- cor ----
    float luminancia = dot(cor, float3(0.299, 0.587, 0.114));
    cor = lerp(float3(luminancia, luminancia, luminancia), cor, Saturacao);
    cor = lerp(cor, Tinta.rgb, Tinta.a);
    cor = cor * (1.0 - Liquido.w) + Liquido.w;

    // ---- luz ----
    float2 luz = float2(-0.55, -0.83);
    float direcao = dot(n, luz);
    float ladoLuz = saturate(direcao);
    float ladoOposto = saturate(-direcao);
    float especular = ladoLuz * ladoLuz + 0.55 * ladoOposto * ladoOposto * ladoOposto;
    float aro = saturate(1.0 - dentro / 1.5);
    float fresnel = umMenosX * umMenosX * umMenosX;
    cor += Brilho * (aro * (0.30 + 0.90 * especular) + fresnel * (0.10 + 0.30 * especular));
    float metadeCima = saturate(-p.y / max(Tamanho.y * 0.5 - Margem, 1.0));
    cor += 0.05 * Brilho * metadeCima;

    // ---- bolha: anel branco fino e um pouco mais clara por dentro ----
    if (Bolha.z > 0.5)
    {
        float t = db + 2.0;
        float aroBolha = exp(-t * t * 0.5);
        cor += Brilho * 0.55 * aroBolha * (0.6 + 0.4 * ladoLuz) + 0.05 * mascara;
    }
    cor = saturate(cor);

    // ---- sombra (forma descida 7 DIP) ----
    float ds = d - 7.0 * n.y;
    float k = saturate(1.0 - ds / max(Margem, 0.001));
    float sombra = Sombra * k * k * step(-1.0, ds) * step(0.5, Margem);

    // ---- juntar (cor pre-multiplicada) ----
    float a = alfa + sombra * (1.0 - alfa);
    return float4(cor * alfa, a);
}


// =====================================================================
//  Versao simples (de recurso): sem bolha nem deformacao liquida.
//  So e usada se a placa grafica nao aceitar a versao completa.
// =====================================================================
float4 mainSimples(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - 0.5) * Tamanho;
    float2 meio = Tamanho * 0.5 - Margem;
    float d;
    float2 n;
    if (Forma < 0.5)
    {
        float r = min(Raio, min(meio.x, meio.y));
        float2 q = abs(p) - meio + r;
        d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
        float2 sinal = step(0.0, p) * 2.0 - 1.0;
        n = (q.x > q.y) ? float2(sinal.x, 0.0) : float2(0.0, sinal.y);
        if (q.x > 0.0 && q.y > 0.0)
        {
            n = normalize(q) * sinal;
        }
    }
    else
    {
        float externo = min(meio.x, meio.y);
        float centro = (externo + RaioInterior) * 0.5;
        float largura = (externo - RaioInterior) * 0.5;
        float comprimento = length(p) + 0.0001;
        d = abs(comprimento - centro) - largura;
        n = p / comprimento * ((comprimento >= centro) ? 1.0 : -1.0);
    }
    float alfa = saturate(0.5 - d);
    float dentro = max(-d, 0.0);
    float x = saturate(dentro / max(Borda, 0.001));
    float umMenosX = 1.0 - x;
    float curva = 1.0 - sqrt(saturate(1.0 - umMenosX * umMenosX));
    float2 duv = -n * curva * Refracao / Tamanho;
    float3 cor = tex2D(Entrada, uv + duv).rgb;
    cor = lerp(cor, Tinta.rgb, Tinta.a);
    cor = cor * (1.0 - Liquido.w) + Liquido.w;
    float direcao = dot(n, float2(-0.55, -0.83));
    float especular = saturate(direcao) * saturate(direcao) + 0.5 * saturate(-direcao);
    float aro = saturate(1.0 - dentro / 1.5);
    cor += Brilho * (aro * (0.30 + 0.90 * especular) + umMenosX * umMenosX * umMenosX * 0.2);
    cor = saturate(cor);
    float ds = d - 7.0 * n.y;
    float k = saturate(1.0 - ds / max(Margem, 0.001));
    float sombra = Sombra * k * k * step(-1.0, ds) * step(0.5, Margem);
    float a = alfa + sombra * (1.0 - alfa);
    return float4(cor * alfa, a);
}
