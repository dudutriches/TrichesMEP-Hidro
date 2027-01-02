using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>O usuário começa a jusante e aponta para montante. Refletir a cota permite aplicar as mesmas
    /// regras de alcance, giro e encaixe na direção do cursor. A rota devolvida já está em coordenadas reais
    /// e na ordem do escoamento, inclusive quando o traçado continua por uma ponta livre.</summary>
    public sealed class TracadoContraEscoamento
    {
        private readonly DestinoRamal _calculo;
        private readonly Dictionary<AlternativaRamal, AlternativaRamal> _originais = new Dictionary<AlternativaRamal, AlternativaRamal>();
        private readonly int? _principalInicial;
        private CapturaPrincipalRamal _chegadaDaPontaAlta;
        public IReadOnlyList<AlternativaRamal> Alternativas { get; private set; }
        public Ponto PontoMm { get; }
        public PontaLivreRamal PontaApontada { get; }
        public DerivacaoRamal DerivacaoApontada { get; }
        public SaidaRamal SaidaNoDesenho { get; private set; }
        public double AnguloNaPrincipal => _chegadaDaPontaAlta?.AnguloNominal(Alternativas[0]) ?? _calculo.AnguloNaOrigem;
        public string SemRota { get; private set; }

        private TracadoContraEscoamento(DestinoRamal calculo, SaidaRamal saidaNoDesenho, int? principalInicial)
        {
            _calculo = calculo;
            _principalInicial = principalInicial;
            SaidaNoDesenho = saidaNoDesenho;
            PontoMm = Refletir(calculo.PontoMm);
            if (calculo.Captura != null) PontaApontada = Refletir(calculo.Captura.Ponta);
            if (calculo.Principal != null) DerivacaoApontada = Refletir(calculo.Principal.Derivacao);
            var alternativas = new List<AlternativaRamal>();
            foreach (var desenho in calculo.Alternativas)
            {
                var rota = desenho.Rota;
                var fisica = new RotaRamal(rota.PontosMm.Reverse().Select(Refletir).ToArray(), rota.DiametroMm, rota.DeclividadePercentual);
                var alternativa = new AlternativaRamal(desenho.Id, desenho.Nome, fisica);
                alternativas.Add(alternativa);
                _originais.Add(alternativa, desenho);
            }
            Alternativas = alternativas.AsReadOnly();
            // As recusas "chega acima/abaixo da ponta" do cálculo refletido descreveriam o tubo de jusante
            // como origem. Para o cursor a montante, expressar o desnível em relação à cota de partida necessária.
            SemRota = calculo.SemRota;
            if ((calculo.Captura?.DesnivelDeChegadaMm ?? calculo.Principal?.DesnivelDeChegadaMm) is double desnivel)
                SemRota = CapturaPrincipalRamal.OrientarCotaAfluente(desnivel) + " " +
                    (calculo.Principal != null || principalInicial.HasValue ? CapturaPrincipalRamal.ReferenciaDoEixo : "A estimativa usa as cotas das duas pontas.");
        }

        public string AvisoPara(AlternativaRamal real)
        {
            if (_chegadaDaPontaAlta != null)
            {
                var transicao = new TransicaoRamal(real.Rota.DiametroMm, PontaApontada.DiametroMm, true);
                return transicao.Avisar("Escoamento para a principal. " + _chegadaDaPontaAlta.AvisoPara(real));
            }
            AlternativaRamal virtualizada = _originais[real];
            string aviso = _calculo.Principal?.AvisoPara(virtualizada) ?? _calculo.Aviso;
            if (!_principalInicial.HasValue) return aviso;
            string peca = AnguloNaPrincipal == 45 ? "junção de 45°" : "tê de 90°";
            string destino = $"Escoamento para o tubo {_principalInicial} por {peca}.";
            return aviso == null ? destino : destino + "\n" + aviso;
        }

        public static TracadoContraEscoamento DaPrincipal(DerivacaoRamal principal, double declividade, double dnRamalMm,
            double minimo, IReadOnlyCollection<PontaLivreRamal> pontas, IReadOnlyCollection<TrechoPrincipalRamal> trechos,
            Ponto cursor, double raio, bool capturar, string soRetoPorque)
        {
            var pontasRefletidas = capturar ? RefletirPontas(pontas) : null;
            TracadoContraEscoamento Avaliar(IReadOnlyCollection<TrechoPrincipalRamal> corpos)
            {
                var destino = DestinoRamal.AvaliarLateralNoSentido(Refletir(principal), declividade, minimo,
                    pontasRefletidas, corpos, Refletir(cursor), raio, capturar, soRetoPorque, dnRamalMm, contraEscoamento: true);
                var r = new TracadoContraEscoamento(destino,
                    destino.SaidaLateral == null ? null : Refletir(destino.SaidaLateral), principal.TuboId);
                if (destino.Captura?.DesnivelDeChegadaMm != null)
                    r.AjustarDaPontaAlta(principal, declividade, dnRamalMm, minimo, soRetoPorque);
                return r;
            }
            var resultado = Avaliar(capturar ? RefletirTrechos(trechos) : null);
            // Uma ponta recusada por cota no cálculo refletido ainda pode ligar com a inclinação real da afluente.
            if (resultado.DerivacaoApontada != null && CapturaRamal.MaisProxima(pontasRefletidas, cursor.X, cursor.Y, raio) != null)
            {
                var pelaPonta = Avaliar(null);
                if (pelaPonta.PontaApontada != null && pelaPonta.Alternativas.Count > 0) return pelaPonta;
            }
            return resultado;
        }

        // A ponta apontada é a afluente real. Sua posição, seu eixo e a folga angular do encaixe limitam
        // o aumento de declividade. O solucionador de chegada à principal já confere o giro da peça a jusante.
        private void AjustarDaPontaAlta(DerivacaoRamal principal, double declividade, double dn, double minimo, string soRetoPorque)
        {
            Ponto eixo = PontaApontada.Direcao;
            double h = Medida.Horizontal(default, eixo);
            if (!(h >= TracadoRamal.HorizontalMinimo)) return;
            var afluente = SaidaDaAfluente(dn, declividade, minimo);
            var chegada = CapturaPrincipalRamal.Avaliar(afluente, principal, -100 * eixo.Z / h);
            var rotas = chegada.Alternativas.Where(a => soRetoPorque == null || a.EhReta).ToArray();
            if (rotas.Length == 0)
            {
                if (chegada.DesnivelDeChegadaMm.HasValue) SemRota = chegada.Recusa;
                return;
            }
            double angulo = chegada.AnguloNominal(rotas[0]);
            Alternativas = rotas.Where(a => chegada.AnguloNominal(a) == angulo).ToArray();
            _chegadaDaPontaAlta = chegada;
            SemRota = null;
            var rota = rotas[0].Rota;
            Ponto anterior = rota.PontosMm[rota.PontosMm.Count - 2], centro = principal.PontoMm;
            double comprimento = Medida.Horizontal(anterior, centro);
            SaidaNoDesenho = new SaidaRamal(centro, (anterior.X - centro.X) / comprimento,
                (anterior.Y - centro.Y) / comprimento, principal.SistemaId, dn, rota.DeclividadePercentual, minimo);
        }

        private SaidaRamal SaidaDaAfluente(double dn, double declividade, double minimo)
        {
            var ponta = PontaApontada;
            var transicao = new TransicaoRamal(dn, ponta.DiametroMm, true);
            return new SaidaRamal(ponta.PosicaoMm, ponta.Direcao.X, ponta.Direcao.Y, ponta.SistemaId, dn, declividade, minimo)
                { BocaDePeca = ponta.BocaDePeca && !transicao.Necessaria };
        }

        public static TracadoContraEscoamento DaPonta(SaidaRamal saidaNoDesenho, double? quedaRealParaFora,
            IReadOnlyCollection<PontaLivreRamal> pontas, IReadOnlyCollection<TrechoPrincipalRamal> trechos,
            Ponto cursor, double raio, bool capturar, string soRetoPorque)
        {
            var destino = DestinoRamal.AvaliarNoSentido(Refletir(saidaNoDesenho),
                capturar ? RefletirPontas(pontas) : null, capturar ? RefletirTrechos(trechos) : null,
                Refletir(cursor), raio, capturar, soRetoPorque, -quedaRealParaFora, contraEscoamento: true);
            return new TracadoContraEscoamento(destino, saidaNoDesenho, null);
        }

        private static Ponto Refletir(Ponto p) => new Ponto(p.X, p.Y, -p.Z);
        private static SaidaRamal Refletir(SaidaRamal s) => new SaidaRamal(Refletir(s.OrigemMm), s.DirecaoX, s.DirecaoY,
            s.SistemaId, s.DiametroMm, s.DeclividadePercentual, s.ComprimentoMinimoMm) { BocaDePeca = s.BocaDePeca };
        private static TrechoPrincipalRamal Refletir(TrechoPrincipalRamal t) => new TrechoPrincipalRamal(t.TuboId,
            Refletir(t.InicioMm), Refletir(t.FimMm), t.DiametroMm, t.SistemaId);
        private static DerivacaoRamal Refletir(DerivacaoRamal d) => new DerivacaoRamal(Refletir(d.Trecho), Refletir(d.PontoMm));
        private static PontaLivreRamal Refletir(PontaLivreRamal p) => new PontaLivreRamal(p.TuboId, p.ConectorId,
            Refletir(p.PosicaoMm), Refletir(p.Direcao), p.DiametroMm, p.SistemaId) { BocaDePeca = p.BocaDePeca, Fluxo = p.Fluxo };
        private static PontaLivreRamal[] RefletirPontas(IReadOnlyCollection<PontaLivreRamal> pontas) =>
            pontas == null ? System.Array.Empty<PontaLivreRamal>() : pontas.Select(Refletir).ToArray();
        private static TrechoPrincipalRamal[] RefletirTrechos(IReadOnlyCollection<TrechoPrincipalRamal> trechos) =>
            trechos == null ? System.Array.Empty<TrechoPrincipalRamal>() : trechos.Select(Refletir).ToArray();
    }
}
