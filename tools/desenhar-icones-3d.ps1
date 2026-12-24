# Desenha artes 3D de icones da faixa por ray marching de SDF:
# - conectar-prumada: prumada com a boca aberta, juncao de 45 graus, joelho de 45 graus encaixado e a
#   ventilacao descendo paralela, como na imagem de referencia do usuario;
# - ventilacao: terminal de ventilacao (corpo, 4 aletas, nervuras e chapeu conico) sobre um toco de tubo,
#   em vista frontal, como a foto do usuario (pedido dele em 17/12/2026: vista frontal e sem ondas);
# - analisar-shafts: piso cinza e, sobre ele, o shaft no verde da familia Shaft_Sugerido_TrichesMEP, aberto na
#   frente, com dois tubos dentro, o de esgoto e o de ventilacao, cada um com uma luva azul.
# O azul e o cinza saem das rampas medidas no Te aprovado (Icons/originais/te.png); no fim o script imprime os
# mesmos percentis, para comparar com os do Te.
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tools\desenhar-icones-3d.ps1 -Icone ventilacao
# Depois: tools\preparar-icones.ps1 -SomenteAmpliados. Esse filtro deixa o analisar-shafts de fora: veja Icons/README.md.
param(
    [Parameter(Mandatory = $true)][ValidateSet('conectar-prumada', 'ventilacao', 'analisar-shafts')][string]$Icone,
    [string]$Saida = ''
)
$ErrorActionPreference = 'Stop'
if (-not $Saida) { $Saida = Join-Path (Split-Path $PSScriptRoot -Parent) "src\TrichesMEP.Hidro\Icons\originais\$Icone.png" }
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

public static class ArteIcone3d {
    public struct V3 {
        public double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) { return new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static V3 operator -(V3 a, V3 b) { return new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static V3 operator -(V3 a) { return new V3(-a.X, -a.Y, -a.Z); }
        public static V3 operator *(V3 a, double k) { return new V3(a.X * k, a.Y * k, a.Z * k); }
        public double Dot(V3 b) { return X * b.X + Y * b.Y + Z * b.Z; }
        public double Len() { return Math.Sqrt(X * X + Y * Y + Z * Z); }
        public V3 Norm() { double l = Len(); return new V3(X / l, Y / l, Z / l); }
        public static V3 Cross(V3 a, V3 b) { return new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
    }

    // Camera ortografica (graus) e geometria, em raios do tubo da prumada. A ventilacao fica em +X.
    const double Elevacao = 28, Azimute = 30;
    const double D = 2.6, Hj = 3.6, Rb = 0.9;
    const double RTubo = 1.0, RInterno = 0.84, RCorpo = 1.12, RBolsa = 1.21, LBolsa = 0.42;
    const double RVent = 0.52, RCorpoVent = 0.62, RBolsaVent = 0.70;
    const double CorpoAbaixo = 2.6, CorpoAcima = 1.05, TopoAcima = 1.1, Base = -1.8;
    // Terminal de ventilacao, em raios do tubo cinza, com z = 0 na base do corpo. As aletas vao da de baixo
    // (VAletaBaixo, assentada no corpo) a de cima (VAletaCima); o nucleo escuro aparece nas frestas.
    // A camera fica a VElevacao graus, o angulo da foto de referencia.
    const double VElevacao = 8, VCorpo = 1.18, VAlturaCorpo = 1.05, VTuboAbaixo = 0.5;
    const double VAletaBaixo = 1.30, VAletaCima = 1.22, VEspessura = 0.14, VPasso = 0.32;
    const double VNucleo = 0.85, VNervura = 1.12, VLarguraNervura = 0.15, FaseNervuras = -60;
    const double VChapeu = 1.26, VAba = 0.10, VApice = 0.40;
    const int VAletas = 4, VNervuras = 6;
    // Shaft, na mesma unidade da prumada, com z = 0 no topo do piso: paredes verdes no fundo e nos lados, frente
    // aberta. O piso passa SBorda das paredes, em planta, e os tubos sobem STuboAcima delas.
    const double SMeiaLargura = 2.45, SMeiaProfundidade = 1.10, SAltura = 3.9, SBorda = 0.50;
    const double SEspessuraPiso = 0.42, SEspessuraParede = 0.32, SEspessuraLuva = 0.13;
    const double SRaioEsgoto = 0.74, SEsgotoX = -1.05, SRaioVent = 0.48, SVentX = 0.95, STuboAcima = 0.95;
    // Pesos da luz; a soma vira a posicao na rampa de cor. Direcoes na base da camera (direita, cima, para a camera).
    const double Ambiente = 0.18, Ceu = 0.12, Chave = 0.75, Enchimento = 0.10, Borda = 0.12;
    const double Brilho = 0.6, Expoente = 28, Interior = 0.72, Contorno = 0.25, Escuro = 0.55;
    const double ChaveX = -0.6, ChaveY = 0.35, ChaveZ = 0.72;
    const double EnchX = 0.75, EnchY = -0.10, EnchZ = 0.65;
    const double BordaX = 0.35, BordaY = 0.55, BordaZ = -0.75;
    // Luz de faixa horizontal, so para o brilho: tubos em pe so pegam brilho de uma luz baixa.
    const double Faixa = 0.36, FaixaExp = 24, FaixaX = -0.75, FaixaZ = 0.66, ExtraCinza = 0.05, ExtraVerde = 0.16;

    // Rampas medidas no te.png (percentis 2, 10, 25, 50, 75, 90 e 98 da luminancia), mais as pontas.
    static readonly double[,] Azul = { {0.00,1,45,112}, {0.18,1,61,142}, {0.32,1,70,165}, {0.48,1,86,195}, {0.64,9,113,229},
        {0.80,41,138,249}, {0.90,94,167,251}, {1.00,143,192,252}, {1.25,205,228,254} };
    static readonly double[,] Cinza = { {0.00,52,56,64}, {0.18,68,72,81}, {0.32,109,113,123}, {0.48,155,158,169}, {0.64,187,191,202},
        {0.80,210,213,224}, {0.90,226,229,240}, {1.00,241,243,250}, {1.25,252,252,254} };
    // Verde da familia Shaft_Sugerido_TrichesMEP (RGB 0, 150, 70) no meio da rampa, nas posicoes de luz das outras duas.
    static readonly double[,] Verde = { {0.00,0,72,34}, {0.18,0,94,44}, {0.32,0,112,52}, {0.48,0,132,62}, {0.64,6,152,72},
        {0.80,40,180,100}, {0.90,94,208,142}, {1.00,146,228,180}, {1.25,210,247,224} };

    static double ts, zE;
    static V3 dirRamal, p0, centroJoelho, meioFaixa;
    static bool ventilacao, shaft;

    static void Preparar() {
        double s2 = Math.Sqrt(2);
        dirRamal = new V3(1 / s2, 0, -1 / s2);
        p0 = new V3(0, 0, Hj);
        // O joelho de 45 graus sai da boca do ramal e termina vertical no eixo da ventilacao (x = D).
        ts = s2 * (D - Rb * (1 - 1 / s2));
        zE = Hj - D + Rb * (1 - s2);
        centroJoelho = new V3(D - Rb, 0, zE);
    }

    static double Clamp(double v, double a, double c) { return v < a ? a : (v > c ? c : v); }

    static double SMin(double a, double c, double k) {
        double h = Clamp(0.5 + 0.5 * (c - a) / k, 0, 1);
        return c + (a - c) * h - k * h * (1 - h);
    }

    // Cilindro macico de a ate c, raio r, arestas arredondadas em rr.
    static double Cilindro(V3 p, V3 a, V3 c, double r, double rr) {
        V3 eixo = c - a; double comp = eixo.Len(); V3 u = eixo * (1 / comp);
        V3 pa = p - a; double t = pa.Dot(u);
        double radial = (pa - u * t).Len();
        double qx = radial - (r - rr), qy = Math.Abs(t - comp / 2) - (comp / 2 - rr);
        double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
        return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - rr;
    }

    // Tubo vertical oco (anel de ri a re) entre z0 e z1: um retangulo arredondado girado em torno do eixo.
    static double TuboOco(V3 p, double ri, double re, double z0, double z1, double rr, out bool interno) {
        double rho = Math.Sqrt(p.X * p.X + p.Y * p.Y);
        double rm = 0.5 * (ri + re), hw = 0.5 * (re - ri), zm = 0.5 * (z0 + z1), hh = 0.5 * (z1 - z0);
        interno = rho < rm;
        double qx = Math.Abs(rho - rm) - (hw - rr), qy = Math.Abs(p.Z - zm) - (hh - rr);
        double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
        return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - rr;
    }

    // Joelho: arco de raio rb no plano XZ, entre os angulos a0 e a1, tubo de raio r.
    static double Arco(V3 p, V3 c0, double rb, double r, double a0, double a1) {
        double qx = p.X - c0.X, qz = p.Z - c0.Z, ang = Math.Atan2(qz, qx);
        if (ang >= a0 && ang <= a1) {
            double rho = Math.Sqrt(qx * qx + qz * qz) - rb, dy = p.Y - c0.Y;
            return Math.Sqrt(rho * rho + dy * dy) - r;
        }
        V3 e0 = new V3(c0.X + rb * Math.Cos(a0), c0.Y, c0.Z + rb * Math.Sin(a0));
        V3 e1 = new V3(c0.X + rb * Math.Cos(a1), c0.Y, c0.Z + rb * Math.Sin(a1));
        return Math.Min((p - e0).Len(), (p - e1).Len()) - r;
    }

    // Caixa centrada em c, de meias medidas m, com as arestas arredondadas em rr.
    static double Caixa(V3 p, V3 c, V3 m, double rr) {
        double qx = Math.Abs(p.X - c.X) - (m.X - rr), qy = Math.Abs(p.Y - c.Y) - (m.Y - rr), qz = Math.Abs(p.Z - c.Z) - (m.Z - rr);
        double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0), oz = Math.Max(qz, 0);
        return Math.Sqrt(ox * ox + oy * oy + oz * oz) + Math.Min(Math.Max(qx, Math.Max(qy, qz)), 0) - rr;
    }

    // Material: 0 tubo ou piso cinza, 1 conexao azul, 2 parede interna do tubo, 3 nucleo escuro do terminal, 4 shaft verde.
    static double Cena(V3 p, out int mat) {
        return shaft ? CenaShaft(p, out mat) : ventilacao ? CenaVentilacao(p, out mat) : CenaPrumada(p, out mat);
    }

    static double CenaShaft(V3 p, out int mat) {
        const double meioPiso = SEspessuraPiso / 2, meiaParede = SEspessuraParede / 2, meiaAltura = SAltura / 2;
        double piso = Caixa(p, new V3(0, 0, -meioPiso), new V3(SMeiaLargura + SBorda, SMeiaProfundidade + SBorda, meioPiso), 0.06);
        double fundo = Caixa(p, new V3(0, SMeiaProfundidade - meiaParede, meiaAltura),
                             new V3(SMeiaLargura, meiaParede, meiaAltura), 0.05);
        // Os dois lados sao um so, espelhado em x = 0.
        double lado = Caixa(new V3(Math.Abs(p.X), p.Y, p.Z), new V3(SMeiaLargura - meiaParede, 0, meiaAltura),
                            new V3(meiaParede, SMeiaProfundidade, meiaAltura), 0.05);
        double verde = Math.Min(fundo, lado);

        bool dentroDoEsgoto, dentroDaVent;
        const double topo = SAltura + STuboAcima;
        double esgoto = TuboOco(p - new V3(SEsgotoX, 0, 0), SRaioEsgoto - 0.15, SRaioEsgoto, 0, topo, 0.035, out dentroDoEsgoto);
        double vent = TuboOco(p - new V3(SVentX, 0, 0), SRaioVent - 0.12, SRaioVent, 0, topo, 0.03, out dentroDaVent);
        double azul = Math.Min(Luva(p, SEsgotoX, SRaioEsgoto, 1.35, 0.55), Luva(p, SVentX, SRaioVent, 2.55, 0.42));

        double d = Math.Min(Math.Min(piso, verde), Math.Min(azul, Math.Min(esgoto, vent)));
        bool interno = (d == esgoto && dentroDoEsgoto) || (d == vent && dentroDaVent);
        mat = d == azul ? 1 : d == verde ? 4 : interno ? 2 : 0;
        return d;
    }

    static double Luva(V3 p, double x, double raioDoTubo, double z, double meiaAltura) {
        return Cilindro(p, new V3(x, 0, z - meiaAltura), new V3(x, 0, z + meiaAltura), raioDoTubo + SEspessuraLuva, 0.05);
    }

    static double CenaVentilacao(V3 p, out int mat) {
        double tubo = Cilindro(p, new V3(0, 0, -VTuboAbaixo), new V3(0, 0, 0.2), RTubo, 0.035);
        double azul = Cilindro(p, new V3(0, 0, 0), new V3(0, 0, VAlturaCorpo), VCorpo, 0.05);
        for (int k = 0; k < VAletas; k++) {
            double z0 = VAlturaCorpo + k * VPasso, r = VAletaBaixo + (VAletaCima - VAletaBaixo) * k / (VAletas - 1);
            azul = Math.Min(azul, Cilindro(p, new V3(0, 0, z0), new V3(0, 0, z0 + VEspessura), r, 0.04));
        }
        double zC = VAlturaCorpo + VAletas * VPasso;
        azul = Math.Min(azul, Math.Min(Chapeu(p, zC), Nervuras(p, VAlturaCorpo, zC + 0.02)));
        double nucleo = Cilindro(p, new V3(0, 0, VAlturaCorpo - 0.05), new V3(0, 0, zC + 0.05), VNucleo, 0.02);
        double d = Math.Min(azul, nucleo);
        if (tubo < d) { mat = 0; return tubo; }
        mat = nucleo < azul ? 3 : 1;
        return d;
    }

    // Chapeu: aba vertical de VAba e cone ate o apice, com a quina de cima arredondada.
    static double Chapeu(V3 p, double zC) {
        const double rr = 0.035;
        double rho = Math.Sqrt(p.X * p.X + p.Y * p.Y), zA = zC + VAba, l = Math.Sqrt(VApice * VApice + VChapeu * VChapeu);
        double lado = rho - VChapeu + rr, cone = ((rho - VChapeu) * VApice + (p.Z - zA) * VChapeu) / l + rr;
        double ox = Math.Max(lado, 0), oy = Math.Max(cone, 0);
        double borda = Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(lado, cone), 0) - rr;
        return Math.Max(borda, zC - p.Z);
    }

    // Nervuras verticais entre as aletas; a primeira fica de frente para a camera (azimute 30 graus).
    static double Nervuras(V3 p, double z0, double z1) {
        double passo = 2 * Math.PI / VNervuras, fase = FaseNervuras * Math.PI / 180;
        double a = fase + Math.Round((Math.Atan2(p.Y, p.X) - fase) / passo) * passo;
        double radial = p.X * Math.Cos(a) + p.Y * Math.Sin(a), lateral = -p.X * Math.Sin(a) + p.Y * Math.Cos(a);
        double r0 = VNucleo - 0.05;
        return Caixa(new V3(radial, lateral, p.Z), new V3(0.5 * (r0 + VNervura), 0, 0.5 * (z0 + z1)),
                     new V3(0.5 * (VNervura - r0), 0.5 * VLarguraNervura, 0.5 * (z1 - z0)), 0.03);
    }

    static double CenaPrumada(V3 p, out int mat) {
        bool interno;
        double zCorpo0 = Hj - CorpoAbaixo, zCorpo1 = Hj + CorpoAcima;
        double topo = TuboOco(p, RInterno, RTubo, zCorpo1 - 0.3, zCorpo1 + TopoAcima, 0.035, out interno);
        double baixo = Cilindro(p, new V3(0, 0, Base), new V3(0, 0, zCorpo0 + 0.3), RTubo, 0.035);
        double vent = Cilindro(p, new V3(D, 0, Base), new V3(D, 0, zE - 0.1), RVent, 0.03);
        double cinza = Math.Min(baixo, vent);
        bool topoGanha = topo < cinza;
        if (topoGanha) cinza = topo;

        double corpo = Cilindro(p, new V3(0, 0, zCorpo0), new V3(0, 0, zCorpo1), RCorpo, 0.05);
        double ramal = Cilindro(p, p0, p0 + dirRamal * (ts - LBolsa + 0.05), RCorpoVent, 0.04);
        double juncao = SMin(corpo, ramal, 0.28);
        double bolsas = Math.Min(Cilindro(p, new V3(0, 0, zCorpo1 - LBolsa), new V3(0, 0, zCorpo1), RBolsa, 0.06),
                                 Cilindro(p, new V3(0, 0, zCorpo0), new V3(0, 0, zCorpo0 + LBolsa), RBolsa, 0.06));
        bolsas = Math.Min(bolsas, Cilindro(p, p0 + dirRamal * (ts - LBolsa), p0 + dirRamal * ts, RBolsaVent, 0.05));
        double joelho = Arco(p, centroJoelho, Rb, RCorpoVent, 0, Math.PI / 4);
        double bolsaJoelho = Cilindro(p, new V3(D, 0, zE - LBolsa), new V3(D, 0, zE + 0.02), RBolsaVent, 0.05);
        double azul = Math.Min(Math.Min(juncao, bolsas), Math.Min(joelho, bolsaJoelho));

        if (azul < cinza) { mat = 1; return azul; }
        mat = (topoGanha && interno) ? 2 : 0;
        return cinza;
    }

    static bool Marchar(V3 ro, V3 rd, out V3 p, out int mat) {
        double t = 0; mat = 0; p = ro;
        for (int i = 0; i < 400; i++) {
            p = ro + rd * t;
            double d = Cena(p, out mat);
            if (d < 2e-4) return true;
            t += d * 0.9;
            if (t > 60) break;
        }
        return false;
    }

    static V3 Normal(V3 p) {
        const double h = 1e-4; int m;
        V3 k1 = new V3(1, -1, -1), k2 = new V3(-1, -1, 1), k3 = new V3(-1, 1, -1), k4 = new V3(1, 1, 1);
        V3 n = k1 * Cena(p + k1 * h, out m) + k2 * Cena(p + k2 * h, out m) + k3 * Cena(p + k3 * h, out m) + k4 * Cena(p + k4 * h, out m);
        return n.Norm();
    }

    static double Oclusao(V3 p, V3 n) {
        double occ = 0, w = 1; int m;
        for (int i = 1; i <= 6; i++) {
            double h = 0.02 + 0.09 * i;
            occ += (h - Cena(p + n * h, out m)) * w;
            w *= 0.8;
        }
        return Clamp(1 - 1.4 * occ, 0, 1);
    }

    static double Sombra(V3 ro, V3 rd, double k) {
        double res = 1, t = 0.02; int m;
        for (int i = 0; i < 64 && t < 12; i++) {
            double h = Cena(ro + rd * t, out m);
            if (h < 1e-4) return 0;
            res = Math.Min(res, k * h / t);
            t += Clamp(h, 0.01, 0.3);
        }
        return Clamp(res, 0, 1);
    }

    static double[] Rampa(double[,] r, double s) {
        int n = r.GetLength(0);
        if (s <= r[0, 0]) return new[] { r[0, 1], r[0, 2], r[0, 3] };
        for (int k = 1; k < n; k++)
            if (s <= r[k, 0]) {
                double t = (s - r[k - 1, 0]) / (r[k, 0] - r[k - 1, 0]);
                return new[] { r[k - 1, 1] + (r[k, 1] - r[k - 1, 1]) * t, r[k - 1, 2] + (r[k, 2] - r[k - 1, 2]) * t, r[k - 1, 3] + (r[k, 3] - r[k - 1, 3]) * t };
            }
        return new[] { r[n - 1, 1], r[n - 1, 2], r[n - 1, 3] };
    }

    static double[] Sombrear(V3 p, int mat, V3 paraCamera, V3 cima, V3 lk, V3 lf, V3 lb, V3 meio) {
        V3 n = Normal(p);
        double ao = Oclusao(p, n);
        double sh = Sombra(p + n * 0.01, lk, 12);
        double s = ao * (Ambiente + Ceu * (0.5 + 0.5 * n.Dot(cima)))
                 + Chave * Math.Max(0, n.Dot(lk)) * (0.35 + 0.65 * sh)
                 + Enchimento * Math.Max(0, n.Dot(lf)) + Borda * Math.Max(0, n.Dot(lb));
        s += Brilho * Math.Pow(Math.Max(0, n.Dot(meio)), Expoente) * sh;
        s += Faixa * Math.Pow(Math.Max(0, n.Dot(meioFaixa)), FaixaExp) * ao;
        if (mat == 0 || mat == 2) s += ExtraCinza * ao;
        if (mat == 4) s += ExtraVerde;
        // Escurece a borda da silhueta, como o contorno discreto das artes aprovadas.
        s *= 1 - Contorno * (1 - Clamp(n.Dot(paraCamera) / 0.35, 0, 1));
        if (mat == 2) s *= Interior;
        if (mat == 3) s *= Escuro;
        return Rampa(mat == 4 ? Verde : mat == 1 || mat == 3 ? Azul : Cinza, s);
    }

    // Percentis de luminancia dos pixels azuis e cinza opacos, no mesmo criterio usado para medir o te.png.
    public static string Medir(Bitmap bmp) {
        var azul = new List<Color>(); var cinza = new List<Color>();
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++) {
                Color c = bmp.GetPixel(x, y);
                if (c.A < 250) continue;
                if (c.B > c.R + 40 && c.B > c.G + 20) azul.Add(c);
                else if (Math.Abs(c.R - c.G) < 14 && Math.Abs(c.G - c.B) < 20) cinza.Add(c);
            }
        return "azul: " + Percentis(azul) + "\ncinza: " + Percentis(cinza);
    }

    static string Percentis(List<Color> lista) {
        if (lista.Count == 0) return "-";
        lista.Sort(delegate(Color a, Color c) { return (0.299 * a.R + 0.587 * a.G + 0.114 * a.B).CompareTo(0.299 * c.R + 0.587 * c.G + 0.114 * c.B); });
        string s = "";
        foreach (int p in new[] { 2, 10, 25, 50, 75, 90, 98 }) {
            Color c = lista[Math.Min(lista.Count - 1, lista.Count * p / 100)];
            s += p + "%(" + c.R + "," + c.G + "," + c.B + ") ";
        }
        return s;
    }

    public static Bitmap Desenhar(string icone, int tamanho, int amostras, int margem) {
        Preparar();
        ventilacao = icone == "ventilacao";
        shaft = icone == "analisar-shafts";
        double el = (ventilacao ? VElevacao : Elevacao) * Math.PI / 180, az = Azimute * Math.PI / 180;
        V3 paraCamera = new V3(Math.Cos(el) * Math.Sin(az), -Math.Cos(el) * Math.Cos(az), Math.Sin(el));
        V3 frente = -paraCamera;
        V3 direita = V3.Cross(frente, new V3(0, 0, 1)).Norm();
        V3 cima = V3.Cross(direita, frente).Norm();
        V3 centro = shaft ? new V3(0, 0, 0.5 * (SAltura + STuboAcima - SEspessuraPiso))
            : ventilacao ? new V3(0, 0, 0.5 * (-VTuboAbaixo + VAlturaCorpo + VAletas * VPasso + VAba + VApice))
            : new V3(D / 2, 0, (Base + Hj + CorpoAcima + TopoAcima) / 2);

        // Passe grosseiro para enquadrar a figura com a margem pedida.
        double meia = 7, umin = 1e9, umax = -1e9, vmin = 1e9, vmax = -1e9; int n = 240;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++) {
                double u = -meia + 2 * meia * (i + 0.5) / n, v = meia - 2 * meia * (j + 0.5) / n;
                V3 pt; int m;
                if (Marchar(centro + direita * u + cima * v - frente * 30, frente, out pt, out m)) {
                    umin = Math.Min(umin, u); umax = Math.Max(umax, u); vmin = Math.Min(vmin, v); vmax = Math.Max(vmax, v);
                }
            }
        double passo = 2 * meia / n;
        umin -= passo; umax += passo; vmin -= passo; vmax += passo;
        double lado = Math.Max(umax - umin, vmax - vmin) * tamanho / (tamanho - 2.0 * margem);
        double uc = (umin + umax) / 2, vc = (vmin + vmax) / 2;

        V3 lk = (direita * ChaveX + cima * ChaveY + paraCamera * ChaveZ).Norm();
        V3 lf = (direita * EnchX + cima * EnchY + paraCamera * EnchZ).Norm();
        V3 lb = (direita * BordaX + cima * BordaY + paraCamera * BordaZ).Norm();
        V3 meio = (lk + paraCamera).Norm();
        V3 faixa = direita * FaixaX + paraCamera * FaixaZ;
        faixa = new V3(faixa.X, faixa.Y, 0).Norm();
        meioFaixa = (faixa + paraCamera).Norm();

        var bmp = new Bitmap(tamanho, tamanho, PixelFormat.Format32bppArgb);
        var dados = bmp.LockBits(new Rectangle(0, 0, tamanho, tamanho), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        int stride = dados.Stride;
        byte[] px = new byte[stride * tamanho];
        Parallel.For(0, tamanho, j => {
            for (int i = 0; i < tamanho; i++) {
                double r = 0, g = 0, bl = 0; int hits = 0;
                for (int sj = 0; sj < amostras; sj++)
                    for (int si = 0; si < amostras; si++) {
                        double u = uc + lado * ((i + (si + 0.5) / amostras) / tamanho - 0.5);
                        double v = vc - lado * ((j + (sj + 0.5) / amostras) / tamanho - 0.5);
                        V3 pt; int m;
                        if (!Marchar(centro + direita * u + cima * v - frente * 30, frente, out pt, out m)) continue;
                        double[] cor = Sombrear(pt, m, paraCamera, cima, lk, lf, lb, meio);
                        r += cor[0]; g += cor[1]; bl += cor[2]; hits++;
                    }
                if (hits == 0) continue;
                int k = j * stride + i * 4;
                px[k] = (byte)Clamp(Math.Round(bl / hits), 0, 255);
                px[k + 1] = (byte)Clamp(Math.Round(g / hits), 0, 255);
                px[k + 2] = (byte)Clamp(Math.Round(r / hits), 0, 255);
                px[k + 3] = (byte)Clamp(Math.Round(255.0 * hits / (amostras * amostras)), 0, 255);
            }
        });
        Marshal.Copy(px, 0, dados.Scan0, px.Length);
        bmp.UnlockBits(dados);
        return bmp;
    }
}
'@
# 1254 px como as artes do ImageGen; 3 x 3 amostras por pixel na borda transparente; 40 px de margem.
$bmp = [ArteIcone3d]::Desenhar($Icone, 1254, 3, 40)
try { $bmp.Save($Saida, [Drawing.Imaging.ImageFormat]::Png); [ArteIcone3d]::Medir($bmp) } finally { $bmp.Dispose() }
"ok: $Saida"
