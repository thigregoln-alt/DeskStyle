// =====================================================================
//  Barra.hlsl  -  o vidro liquido da barra de tarefas do Aro
//  Pixel shader 3.0. E o mesmo vidro do anel (Vidro.hlsl), com outra forma:
//
//   1. Forma: colada ao fundo do ecra, cantos redondos em cima e, em baixo,
//      as pontas abrem para fora (como se o vidro escorresse para a borda).
//   2. Bolha: um retangulo redondo de vidro por baixo do que tem o rato em cima.
//      Desliza de um icone para o outro, amplia o fundo e ilumina-o.
//   3. Luz do rato: a borda de cima brilha mais perto do rato.
//
//  Usa os mesmos registos do Vidro.hlsl (ver EfeitoVidro.cs).
// =====================================================================

sampler2D Entrada : register(s0);

float2 Tamanho      : register(c0);   // tamanho do elemento em DIP
float  Raio         : register(c2);   // raio dos cantos de cima
float  Refracao     : register(c4);   // quanto o fundo entorta (DIP)
float  Borda        : register(c5);   // largura da zona curva do vidro (DIP)
float  Brilho       : register(c6);   // forca dos brilhos
float4 Tinta        : register(c7);   // cor por cima (rgb) e quantidade (a)
float  Saturacao    : register(c8);   // 1 = normal
float  Dispersao    : register(c9);   // separacao das cores na refracao
float  Margem       : register(c10);  // largura das pontas de baixo
float4 Bolha        : register(c12);  // xy = centro da bolha (DIP, a partir do meio), zw = metade da largura e da altura
float4 Liquido      : register(c13);  // x = forca da bolha, y = forca da luz do rato, z = x do rato, w = nevoa
float  Lente        : register(c14);  // ampliacao dentro da bolha


// Distancia a forma da barra (negativa dentro). Em baixo nao ha borda: o vidro continua para la do ecra.
float distanciaBarra(float2 p)
{
    float2 meio = Tamanho * 0.5;
    float ax = abs(p.x);
    float lado = meio.x - Margem;
    float r = Raio;
    float2 q = float2(ax - lado + r, (1.0 - meio.y) + r - p.y);
    float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
    // pontas: por fora de um circulo encostado ao lado e ao fundo
    float2 c = float2(lado + Margem, meio.y - Margem);
    float ponta = Margem - length(float2(ax, p.y) - c);
    return (p.y > c.y) ? ponta : d;
}

float distanciaBolha(float2 p)
{
    float r = min(11.0, min(Bolha.z, Bolha.w));
    float2 q = abs(p - Bolha.xy) - Bolha.zw + r;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}


float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - 0.5) * Tamanho;
    float d = distanciaBarra(p);
    float alfa = saturate(0.5 - d);

    // direcao "para fora" da borda (diferencas finitas)
    float gx = distanciaBarra(p + float2(1.0, 0.0)) - d;
    float gy = distanciaBarra(p + float2(0.0, 1.0)) - d;
    float2 n = normalize(float2(gx, gy) + 0.00001);

    // ---- refracao (perfil de tubo: plano no meio, curvo na borda) ----
    float dentro = max(-d, 0.0);
    float umMenosX = 1.0 - saturate(dentro / max(Borda, 0.001));
    float curva = 1.0 - sqrt(saturate(1.0 - umMenosX * umMenosX));
    float2 desvio = -n * curva * Refracao;

    // ---- bolha: amplia o fundo e entorta-o na borda dela ----
    float db = distanciaBolha(p);
    float mascara = saturate(0.5 - db) * Liquido.x;
    float bordaBolha = saturate(1.0 + db / 7.0);
    desvio -= (p - Bolha.xy) * (Lente + 0.30 * bordaBolha * bordaBolha) * mascara;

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

    // ---- luz da borda ----
    float2 luz = float2(-0.55, -0.83);
    float ladoLuz = saturate(dot(n, luz));
    float ladoOposto = saturate(-dot(n, luz));
    float especular = ladoLuz * ladoLuz + 0.55 * ladoOposto * ladoOposto * ladoOposto;
    float aro = saturate(1.0 - dentro / 1.5);
    float fresnel = umMenosX * umMenosX * umMenosX;
    cor += Brilho * (aro * (0.24 + 0.36 * especular) + fresnel * (0.05 + 0.14 * especular));

    // ---- luz do rato ----
    float longe = (p.x - Liquido.z) / 80.0;
    float perto = exp(-longe * longe) * Liquido.y;
    cor += Brilho * perto * (aro * 0.50 + fresnel * 0.14);

    // ---- bolha: mais clara por dentro, com uma linha fina a volta ----
    float t = db + 0.8;
    float aroBolha = exp(-t * t * 1.6) * Liquido.x;
    float cima = saturate(0.5 - (p.y - Bolha.y) / (2.0 * max(Bolha.w, 1.0)));
    cor += mascara * (0.085 + 0.055 * cima) + Brilho * aroBolha * (0.08 + 0.26 * cima);
    cor = saturate(cor);

    return float4(cor * alfa, alfa);
}
