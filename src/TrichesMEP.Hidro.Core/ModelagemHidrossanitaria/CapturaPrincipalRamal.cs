using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Chegada ao eixo de uma tubulação por junção a 45° ou tê a 90°. A cota e a posição da
    /// principal ficam fixas durante toda a busca.</summary>
    public sealed class CapturaPrincipalRamal
    {
        public const double ToleranciaAngularGraus = 0.005;
        private readonly List<AlternativaRamal> _alternativas = new List<AlternativaRamal>();
        private readonly Dictionary<AlternativaRamal, double> _angulos = new Dictionary<AlternativaRamal, double>();
        private readonly Dictionary<AlternativaRamal, string> _avisos = new Dictionary<AlternativaRamal, string>();
        private double _residuoMaisProximo = double.PositiveInfinity;

        private CapturaPrincipalRamal(DerivacaoRamal derivacao) { Derivacao = derivacao; }
        public DerivacaoRamal Derivacao { get; }
        public IReadOnlyList<AlternativaRamal> Alternativas => _alternativas.AsReadOnly();
        public string Recusa { get; private set; }
        public string Aviso => _alternativas.Count == 0 ? null : AvisoPara(_alternativas[0]);
        public double ElevarAfluenteMm { get; private set; }
        public double? DesnivelDeChegadaMm => _alternativas.Count == 0 && Medida.Finito(_residuoMaisProximo)
            ? (double?)_residuoMaisProximo : null;
        public double AnguloNominal(AlternativaRamal alternativa) => _angulos[alternativa];
        public string AvisoPara(AlternativaRamal alternativa) => _avisos[alternativa];

        public static CapturaPrincipalRamal NoCursor(SaidaRamal saida, IReadOnlyCollection<TrechoPrincipalRamal> trechos,
            double xMm, double yMm, double raioMm, double? declividadeOrigemPercentual = null,
            DerivacaoRamal origemLateral = null, double anguloOrigemGraus = 45)
        {
            if (trechos == null || !Medida.Finito(raioMm) || raioMm < 0) return null;
            Ponto cursor = new Ponto(xMm, yMm, 0);
            var perto = trechos.Select(t => t.Projetar(xMm, yMm, 0)).Where(d => d != null)
                .Select(d => new { Corte = d, Distancia = RotaRamal.Horizontal(cursor, d.PontoMm) })
                .Where(p => p.Distancia <= raioMm).OrderBy(p => p.Distancia).ToArray();
            if (perto.Length == 0) return null;
            // Em planta, tubos em cotas diferentes podem coincidir. No empate, prevalece o que admite a ligação.
            return perto.TakeWhile(p => p.Distancia <= perto[0].Distancia + Medida.Epsilon)
                .Select(p => Avaliar(saida, p.Corte, declividadeOrigemPercentual, origemLateral, anguloOrigemGraus))
                .OrderBy(c => c.Recusa != null).First();
        }

        public static CapturaPrincipalRamal Avaliar(SaidaRamal saida, DerivacaoRamal derivacao, double? declividadeOrigemPercentual = null,
            DerivacaoRamal origemLateral = null, double anguloOrigemGraus = 45)
        {
            var captura = new CapturaPrincipalRamal(derivacao);
            captura.Recusa = captura.Calcular(saida, declividadeOrigemPercentual, origemLateral, anguloOrigemGraus);
            return captura;
        }

        private string Calcular(SaidaRamal saida, double? declividadeOrigem, DerivacaoRamal origemLateral, double anguloOrigemGraus)
        {
            if (Derivacao == null || saida == null) return "Selecione um ramal e o corpo de um tubo reto.";
            if (Derivacao.SistemaId != saida.SistemaId) return "A principal pertence a outro sistema de tubulação.";
            if (!Medida.Positivo(saida.DiametroMm) || !Medida.Positivo(saida.ComprimentoMinimoMm) ||
                !Medida.Positivo(saida.DeclividadePercentual) || !Medida.Finito(saida.OrigemMm)) return "A saída do ramal tem medidas inválidas.";
            if (saida.DiametroMm > Derivacao.DiametroMm + TracadoRamal.ToleranciaDeDnMm)
                return $"A principal é DN {Numero(Derivacao.DiametroMm)}, menor que o ramal DN {Numero(saida.DiametroMm)}.";
            if (Derivacao.Trecho.DeclividadePercentual < 0.1) return "O tubo tem menos de 0,1% de queda e não define o sentido da junção.";
            Ponto alvo = Derivacao.PontoMm;
            double margem = Math.Max(2 * Derivacao.DiametroMm, saida.ComprimentoMinimoMm);
            if (Math.Min(RotaRamal.Horizontal(Derivacao.Trecho.InicioMm, alvo),
                RotaRamal.Horizontal(Derivacao.Trecho.FimMm, alvo)) + Medida.Epsilon < margem)
                return $"Aproxime o cursor do meio do tubo. A conexão precisa de {Centimetros(margem)} livres até cada extremidade.";

            double origem = declividadeOrigem ?? saida.DeclividadePercentual;
            if (!Medida.Finito(origem)) return "Não foi possível ler a inclinação da saída.";
            double minimo = saida.DeclividadePercentual, maximo = Math.Max(5, minimo);
            if (origemLateral == null)
            {
                double anguloOrigem = Math.Atan(origem / 100);
                double limiteLuva = TracadoRamal.LimiteDeAlinhamentoGraus * Math.PI / 180;
                minimo = Math.Max(minimo, 100 * Math.Tan(anguloOrigem - limiteLuva));
                maximo = Math.Min(maximo, 100 * Math.Tan(anguloOrigem + limiteLuva));
            }
            else if (origemLateral.TuboId == Derivacao.TuboId)
                return "Escolha outro tubo para receber o ramal.";
            if (minimo > maximo + 1e-8) return "A inclinação da saída não admite a declividade pedida dentro do alinhamento da luva.";

            foreach (double graus in new[] { 45d, 90d })
            {
                // Com giro zero, a queda do braço é a componente vertical do eixo principal vezes cos(ângulo).
                double s = Derivacao.Trecho.DeclividadePercentual / 100;
                double vertical = graus == 90 ? 0 : Math.Sqrt(0.5) * s / Math.Sqrt(1 + s * s);
                double baseGiro = Math.Max(minimo, 100 * vertical / Math.Sqrt(1 - vertical * vertical));
                if (baseGiro <= maximo + 1e-8)
                    Procurar(saida, origem, graus, Math.Min(baseGiro, maximo), maximo, origemLateral, anguloOrigemGraus);
            }
            if (_alternativas.Count > 0)
            {
                _alternativas.Sort((a, b) =>
                {
                    int ordem = a.Rota.DeclividadePercentual.CompareTo(b.Rota.DeclividadePercentual);
                    return ordem != 0 ? ordem : a.Rota.PontosMm.Count.CompareTo(b.Rota.PontosMm.Count);
                });
                ElevarAfluenteMm = 0;
                return null;
            }
            if (Medida.Finito(_residuoMaisProximo))
            {
                if (_residuoMaisProximo < 0)
                    ElevarAfluenteMm = -_residuoMaisProximo;
                return OrientarCotaAfluente(_residuoMaisProximo) + " " + ReferenciaDoEixo;
            }
            return "O ramal não chega ao ponto indicado a favor do escoamento com junção de 45° ou tê de 90°. Confira a direção da saída e o espaço para as curvas.";
        }

        internal const string ReferenciaDoEixo = "A estimativa usa o eixo da principal. Confira a medida na boca da conexão.";

        internal static string OrientarCotaAfluente(double desnivelMm)
        {
            string medida = Centimetros(Math.Ceiling(Math.Abs(desnivelMm)));
            return desnivelMm < 0 ? $"Eleve a tubulação afluente em cerca de {medida}."
                : $"Baixe a tubulação afluente em cerca de {medida} ou escolha outro percurso.";
        }

        private void Procurar(SaidaRamal saida, double origem, double graus, double minimo, double maximo,
            DerivacaoRamal origemLateral, double anguloOrigemGraus)
        {
            Ponto alvo = Derivacao.PontoMm;
            double queda = saida.OrigemMm.Z - alvo.Z;
            var cache = new Dictionary<double, IReadOnlyList<AlternativaRamal>>();
            IReadOnlyList<AlternativaRamal> Em(double percentual)
            {
                if (!cache.TryGetValue(percentual, out var rotas))
                    cache[percentual] = rotas = Rotas(saida, graus, percentual);
                return rotas;
            }
            var aceitas = new HashSet<string>();
            foreach (double inicio in new[] { minimo, maximo }.Distinct())
            foreach (AlternativaRamal candidata in Em(inicio))
            {
                var alternativa = candidata;
                for (int i = 0; alternativa != null && i < 12 && !aceitas.Contains(alternativa.Id); i++)
                {
                    RotaRamal rota = alternativa.Rota;
                    double percentual = rota.DeclividadePercentual;
                    double residuo = queda - rota.QuedaMm;
                    if (AngulosConferem(saida, origem, rota, graus, origemLateral, anguloOrigemGraus))
                    {
                        if (Math.Abs(residuo) < 1e-7)
                        {
                            Registrar(alternativa, graus, saida);
                            aceitas.Add(alternativa.Id);
                            break;
                        }
                        if (Math.Abs(residuo) < Math.Abs(_residuoMaisProximo)) _residuoMaisProximo = residuo;
                    }
                    // O giro muda ligeiramente a projeção dos 45° e o comprimento em planta. Recalcula os
                    // vértices a cada declividade, sem deslocar o corte e sem forçar o Z de uma curva.
                    double proxima = Math.Max(minimo, Math.Min(maximo, 100 * queda / rota.ComprimentoHorizontalMm));
                    if (Math.Abs(proxima - percentual) < 1e-12) break;
                    alternativa = Em(proxima).FirstOrDefault(a => a.Id == candidata.Id);
                }
            }
        }

        private IReadOnlyList<AlternativaRamal> Rotas(SaidaRamal saida, double graus, double percentual)
        {
            Ponto alvo = Derivacao.PontoMm, o = saida.OrigemMm;
            double dx = alvo.X - o.X, dy = alvo.Y - o.Y;
            var rotas = new List<AlternativaRamal>();
            if (!Derivacao.DirecaoDoBraco(percentual, graus, dx, dy, out Ponto eixo, out _)) return rotas;
            double direto = RotaRamal.Horizontal(o, alvo);
            if (direto + Medida.Epsilon < saida.ComprimentoMinimoMm) return rotas;
            var fim = new Ponto(alvo.X, alvo.Y, o.Z - direto * percentual / 100);
            rotas.Add(new AlternativaRamal(AlternativaRamal.Reta, "Ramal reto",
                new RotaRamal(new[] { o, fim }, saida.DiametroMm, percentual)));

            // Traçar de trás para a frente fixa a tangente de chegada, que é a direção do braço girado.
            // Ao inverter a ordem dos pontos, recompõe-se a queda a partir da cota efetiva da afluente.
            var reversa = new SaidaRamal(new Ponto(alvo.X, alvo.Y, 0), -eixo.X, -eixo.Y,
                saida.SistemaId, saida.DiametroMm, percentual, saida.ComprimentoMinimoMm);
            foreach (var a in TracadoRamal.CalcularAlternativas(reversa, o.X, o.Y, out _))
            {
                if (a.EhReta) continue;
                var pontos = a.Rota.PontosMm.Reverse().ToArray();
                if (RotaRamal.Horizontal(pontos[0], o) > Medida.Epsilon) continue;
                pontos[0] = o;
                for (int i = 1; i < pontos.Length; i++)
                {
                    double z = pontos[i - 1].Z - RotaRamal.Horizontal(pontos[i - 1], pontos[i]) * percentual / 100;
                    pontos[i] = new Ponto(pontos[i].X, pontos[i].Y, z);
                }
                rotas.Add(new AlternativaRamal(a.Id, pontos.Length == 3 ? "Uma curva de 45°" : "Desvio com duas curvas de 45°",
                    new RotaRamal(pontos, saida.DiametroMm, percentual)));
            }
            return rotas;
        }

        private bool AngulosConferem(SaidaRamal saida, double origem, RotaRamal rota, double graus,
            DerivacaoRamal origemLateral, double anguloOrigemGraus)
        {
            var pontos = rota.PontosMm;
            double h = Math.Sqrt(saida.DirecaoX * saida.DirecaoX + saida.DirecaoY * saida.DirecaoY);
            if (!Medida.Positivo(h)) return false;
            var eixoOrigem = new Ponto(saida.DirecaoX / h, saida.DirecaoY / h, -origem / 100);
            Ponto primeiro = Vetor(pontos[0], pontos[1]);
            if (origemLateral == null)
            {
                if (Cosseno(primeiro, eixoOrigem) < TracadoRamal.CossenoDeAlinhamento - 1e-12) return false;
            }
            else
            {
                if (!origemLateral.DirecaoDoBraco(rota.DeclividadePercentual, anguloOrigemGraus, saida.DirecaoX, saida.DirecaoY,
                    out Ponto esperado, out _) || Cosseno(primeiro, esperado) < Math.Cos(ToleranciaAngularGraus * Math.PI / 180))
                    return false;
            }
            Ponto ultimo = Vetor(pontos[pontos.Count - 2], pontos[pontos.Count - 1]);
            Ponto a = Derivacao.Trecho.InicioMm, b = Derivacao.Trecho.FimMm;
            Ponto jusante = a.Z >= b.Z ? Vetor(a, b) : Vetor(b, a);
            double cos = Cosseno(jusante, ultimo);
            double angulo = Math.Acos(Math.Max(-1, Math.Min(1, cos))) * 180 / Math.PI;
            return Math.Abs(angulo - graus) <= ToleranciaAngularGraus;
        }

        private static Ponto Vetor(Ponto a, Ponto b) => new Ponto(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        private static double Cosseno(Ponto a, Ponto b) => (a.X * b.X + a.Y * b.Y + a.Z * b.Z) /
            (Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z) * Math.Sqrt(b.X * b.X + b.Y * b.Y + b.Z * b.Z));

        private void Registrar(AlternativaRamal a, double graus, SaidaRamal saida)
        {
            _alternativas.Add(a);
            _angulos.Add(a, graus);
            Derivacao.DirecaoDoBraco(a.Rota.DeclividadePercentual, graus, Derivacao.PontoMm.X - saida.OrigemMm.X,
                Derivacao.PontoMm.Y - saida.OrigemMm.Y, out _, out double giro);
            string peca = graus == 45 ? "Junção de 45°" : "Tê de 90°";
            _avisos[a] = $"{peca} no tubo {Derivacao.TuboId} · ramal a {Numero(a.Rota.DeclividadePercentual, "0.###")}% · giro de {Numero(giro)}°.";
        }
    }
}
