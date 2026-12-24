using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Onde um shaft pode ficar no pavimento: os locais encostados em pilar e parede, o ponto do usuário e os motivos
    /// geométricos de descarte. Não calcula rota. A geometria de cada face fica em <see cref="FaceDeApoio"/>.</summary>
    public sealed class GeradorDeCandidatos
    {
        private const double PassoNaFaceMm = 250;
        private const double EncostoDoUsuarioMm = 300;
        private const double ApoioEmbaixoMm = 100; // em cada direção, a partir da borda do shaft
        internal const double RecuoDeContatoMm = 1; // encostar não é sobrepor
        // Mais perto que isto, duas posições são uma só: nenhuma delas bate no que limita a outra.
        internal const double MesmaPosicaoMm = RecuoDeContatoMm - Tolerancia;
        private const double FrenteDoVaoMm = 600;

        private readonly PavimentoLido _analisado;
        private readonly IReadOnlyList<ShaftExistente> _sugeridos;
        private readonly IReadOnlyList<PrumadaDeEntrada> _prumadas;
        private readonly IReadOnlyList<FaceDeApoio> _faces;
        private readonly IReadOnlyList<Prisma> _paredesLevesAbaixo;
        private readonly IReadOnlyList<Prisma> _apoiosAbaixo; // nulo com destino ou sem pavimento de baixo: não avisa
        // Na ordem de MotivoDeDescarte: vale o primeiro que o local sobrepõe. O que só impede a descida dos tubos pode avançar
        // sob o shaft; os outros impedem o shaft inteiro, até a borda.
        private readonly IReadOnlyList<(MotivoDeDescarte Motivo, string Referencia, RegiaoEmPlanta Regiao, bool SoNaDescida)>
            _impedimentos;

        /// <param name="abaixo">Nulo quando não há pavimento inferior.</param>
        /// <param name="comDestino">Sem destino, a prumada continua descendo no pavimento de baixo, e o local sem apoio ali
        /// recebe aviso.</param>
        public GeradorDeCandidatos(PavimentoLido analisado, PavimentoLido abaixo, bool comDestino,
            IReadOnlyList<RegiaoEmPlanta> areasSemShaft, IReadOnlyList<ShaftExistente> existentes, IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            if (prumadas == null || prumadas.Count == 0)
                throw new ArgumentException("O shaft precisa de ao menos uma prumada.", nameof(prumadas));
            _analisado = analisado; _prumadas = prumadas;
            _sugeridos = existentes.Where(s => s.Situacao == SituacaoDoShaft.Sugerido).ToList();
            _faces = analisado.Apoios.SelectMany(FaceDeApoio.De).ToList();
            _paredesLevesAbaixo = DoPavimento(abaixo, CategoriaDoPrisma.ParedeLeve);
            _apoiosAbaixo = comDestino ? null : abaixo?.Apoios;

            var escadas = analisado.Da(CategoriaDoPrisma.Escada).Concat(DoPavimento(abaixo, CategoriaDoPrisma.Escada));
            var obstaculos = analisado.Da(CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.ParedeLeve,
                CategoriaDoPrisma.NaoClassificado);
            var estruturaAbaixo = DoPavimento(abaixo, CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural,
                CategoriaDoPrisma.NaoClassificado);
            _impedimentos = areasSemShaft.Select(a => (MotivoDeDescarte.AreaSemShaft, (string)null, a, false))
                .Concat(Impedimentos(MotivoDeDescarte.AreaSemShaft, escadas, soNaDescida: false))
                .Concat(Impedimentos(MotivoDeDescarte.Obstruido, obstaculos, soNaDescida: false))
                .Concat(existentes.Where(s => s.Situacao == SituacaoDoShaft.Aprovado)
                    .Select(s => (MotivoDeDescarte.Obstruido, s.Codigo, new RegiaoEmPlanta(s.Retangulo), false)))
                .Concat(analisado.Da(CategoriaDoPrisma.PortaOuJanela)
                    .Select(v => (MotivoDeDescarte.PortaOuJanela, v.Referencia, FrenteDoVao(v.Regiao.Contorno), false)))
                .Concat(Impedimentos(MotivoDeDescarte.VigaDoPiso, analisado.VigasDoPiso, soNaDescida: true))
                .Concat(Impedimentos(MotivoDeDescarte.EstruturaAbaixo, estruturaAbaixo, soNaDescida: true)).ToList();
        }

        /// <summary>Em cada face de apoio com comprimento para o shaft, um local em cada posição dela.</summary>
        public IReadOnlyList<LocalDeShaft> Gerar(DimensoesDoShaft dimensoes) => _faces.SelectMany(face =>
            CentrosNaFaceMm(face, dimensoes).Select(centroMm => face.Local(centroMm, dimensoes, doUsuario: false))).ToList().AsReadOnly();

        /// <summary>O clique encosta numa face ao alcance, no primeiro lugar tentado que não sobrepõe obstáculo e está à
        /// vista dele; sem nenhum, no primeiro tentado. Longe de toda face, o shaft fica solto onde foi clicado, com a largura
        /// paralela à face mais próxima ou, sem apoio no pavimento, ao eixo X.</summary>
        public LocalDeShaft DoUsuario(Ponto clique, DimensoesDoShaft dimensoes)
        {
            // Pela sobreposição, não pelo motivo de Verificar: fora da laje ou em área sem shaft, a parede também desloca.
            List<RegiaoEmPlanta> obstaculos = _impedimentos.Where(i => i.Motivo == MotivoDeDescarte.Obstruido)
                .Select(i => i.Regiao).ToList();
            // O que está sob o clique não esconde lugar nenhum: clicar dentro da parede vale.
            List<RegiaoEmPlanta> escondem = obstaculos.Where(o => !o.Cobre(clique, RecuoDeContatoMm)).ToList();
            LocalDeShaft primeiro = null;
            foreach (LocalDeShaft local in Tentativas(clique, dimensoes))
            {
                primeiro = primeiro ?? local;
                Ponto[] contato = local.Recuado(RecuoDeContatoMm, RecuoDeContatoMm);
                if (!obstaculos.Any(o => o.Sobrepoe(contato)) &&
                    !escondem.Any(o => o.Sobrepoe(new[] { clique, local.Centro }))) return local;
            }
            if (primeiro != null) return primeiro;
            // Pela face, e não por um eixo do modelo: o mesmo prédio girado tem de dar o mesmo resultado.
            Ponto direcao = FacesPorDistancia(clique, dimensoes).Select(m => m.Face.Direcao).DefaultIfEmpty(new Ponto(1, 0, 0)).First();
            return new LocalDeShaft(clique, direcao, dimensoes, null, -1, doUsuario: true);
        }

        /// <summary>Só os motivos geométricos. As rotas e a queda são de quem analisa.</summary>
        public VerificacaoDoLocal Verificar(LocalDeShaft local)
        {
            var avanco = AvancoAceitoMm(local.Dimensoes);
            Ponto[] contato = local.Recuado(RecuoDeContatoMm, RecuoDeContatoMm);
            Ponto[] descida = local.Recuado(RecuoDeContatoMm + avanco.NaLarguraMm, RecuoDeContatoMm + avanco.NaProfundidadeMm);
            Ponto[] pontos = NovePontos(contato);

            var avisos = new List<string>();
            if (pontos.Any(NaAbertura)) avisos.Add("Abertura existente na laje");
            avisos.AddRange(_paredesLevesAbaixo.Where(p => p.Regiao.Sobrepoe(descida))
                .Select(p => "Parede no pavimento de baixo: " + p.Referencia));
            if (local.Apoio == null) avisos.Add("Solto no ambiente: pede aval da ARQ");
            Ponto[] alcanceEmbaixo = local.Recuado(-ApoioEmbaixoMm, -ApoioEmbaixoMm);
            if (_apoiosAbaixo != null && !_apoiosAbaixo.Any(a => a.Regiao.Sobrepoe(alcanceEmbaixo)))
                avisos.Add("Sem pilar nem parede embaixo: a prumada fica solta no pavimento de baixo.");
            // Já inserido é só o que está no mesmo lugar: o que apenas sobrepõe continua livre para ser escolhido.
            string jaInserido = null;
            foreach (ShaftExistente sugerido in _sugeridos)
                if (local.Coincide(sugerido.Retangulo)) jaInserido = jaInserido ?? sugerido.Codigo;
                else if (local.Sobrepoe(sugerido.Retangulo)) avisos.Add("Sobrepõe o shaft sugerido " + sugerido.Codigo);

            // Do lado de fora da fachada não há entreforro.
            if (!pontos.All(p => _analisado.SobreOPiso(p) && _analisado.SobOTeto(p)))
                return new VerificacaoDoLocal(MotivoDeDescarte.ForaDaLaje, null, jaInserido, avisos);
            var impedimento = _impedimentos.FirstOrDefault(i => i.Regiao.Sobrepoe(i.SoNaDescida ? descida : contato));
            return new VerificacaoDoLocal(impedimento.Motivo, impedimento.Referencia, jaInserido, avisos);
        }

        /// <summary>Os centros do shaft ao longo de uma face com comprimento para ele, do início ao fim: as duas pontas, rente
        /// a cada impedimento que entra na faixa do shaft e a cada lado de furo dele, de um lado e do outro, e os passos a um
        /// passo ou mais de toda posição rente. Assim, todo vão livre em que o shaft cabe tem um local encostado em cada lado.</summary>
        private List<double> CentrosNaFaceMm(FaceDeApoio face, DimensoesDoShaft dimensoes)
        {
            double larguraMm = dimensoes.LarguraMm, sobraMm = face.ComprimentoMm - larguraMm;
            var inicios = new List<double>();
            if (sobraMm < -Medida.Epsilon) return inicios;

            var avancoNaDescida = AvancoAceitoMm(dimensoes);
            var rentes = new List<double>();
            foreach (var impedimento in _impedimentos)
            {
                var (naLarguraMm, naProfundidadeMm) = impedimento.SoNaDescida ? avancoNaDescida : (0, 0);
                foreach (var (deMm, ateMm) in face.ExtensoesNaFaixa(impedimento.Regiao, dimensoes.ProfundidadeMm, naProfundidadeMm))
                    foreach (double inicioMm in new[] { deMm + naLarguraMm - larguraMm, ateMm - naLarguraMm })
                        // A posição que cai fora da face, até o recuo de contato, vale a ponta.
                        if (inicioMm >= -RecuoDeContatoMm && inicioMm <= sobraMm + RecuoDeContatoMm)
                            rentes.Add(Math.Max(0, Math.Min(sobraMm, inicioMm)));
            }
            var passos = new List<double>();
            for (double passoMm = PassoNaFaceMm; passoMm < sobraMm; passoMm += PassoNaFaceMm)
                if (rentes.All(r => Math.Abs(r - passoMm) >= PassoNaFaceMm - Medida.Epsilon)) passos.Add(passoMm);

            // Nesta ordem: de duas posições quase iguais fica a ponta e, entre as rentes, a mais próxima do início da face.
            foreach (double inicioMm in new[] { 0, sobraMm }.Concat(rentes.OrderBy(r => r)).Concat(passos))
                if (inicios.All(i => Math.Abs(i - inicioMm) >= MesmaPosicaoMm)) inicios.Add(inicioMm);
            return inicios.OrderBy(i => i).Select(i => i + larguraMm / 2).ToList();
        }

        /// <summary>Os lugares de Meu ponto, na ordem de tentativa: as faces ao alcance, da mais próxima à mais distante e,
        /// em cada uma, o retângulo centrado no clique, que desliza para caber, e depois as posições da face, da mais próxima
        /// do clique à mais distante, enquanto ele estiver ao alcance da borda do shaft ao longo dela.</summary>
        private IEnumerable<LocalDeShaft> Tentativas(Ponto clique, DimensoesDoShaft dimensoes)
        {
            double meiaLarguraMm = dimensoes.LarguraMm / 2;
            foreach (var (face, noClique) in FacesPorDistancia(clique, dimensoes).Where(m => m.Clique.DistanciaMm <= EncostoDoUsuarioMm))
            {
                // Em face mais curta que o shaft, o centro só não passa das pontas dela.
                double margemMm = face.ComprimentoMm >= dimensoes.LarguraMm - Medida.Epsilon ? meiaLarguraMm : 0;
                yield return face.Local(Math.Max(margemMm, Math.Min(face.ComprimentoMm - margemMm, noClique.AoLongoMm)),
                    dimensoes, doUsuario: true);
                foreach (var (centroMm, _) in CentrosNaFaceMm(face, dimensoes)
                    .Select(c => (CentroMm: c, DoCliqueMm: Medida.SemRuido(Math.Abs(c - noClique.AoLongoMm))))
                    .Where(p => p.DoCliqueMm <= meiaLarguraMm + EncostoDoUsuarioMm).OrderBy(p => p.DoCliqueMm))
                    yield return face.Local(centroMm, dimensoes, doUsuario: true);
            }
        }

        /// <summary>As faces de apoio, da mais próxima do clique à mais distante, cada uma com a medida do clique nela.</summary>
        private IEnumerable<(FaceDeApoio Face, (double DistanciaMm, double AoPlanoMm, double AoLongoMm) Clique)> FacesPorDistancia(
            Ponto clique, DimensoesDoShaft dimensoes) => _faces
            .Select(f => (Face: f, Clique: f.Medir(clique, dimensoes.ProfundidadeMm)))
            // No empate, quando o retângulo cobre as duas faces de uma parede fina, vale a do lado do clique; no canto exato,
            // a face em que cabe mais do shaft.
            .OrderBy(m => m.Clique.DistanciaMm).ThenBy(m => m.Clique.AoPlanoMm)
            .ThenByDescending(m => Medida.SemRuido(Math.Min(m.Face.ComprimentoMm, dimensoes.LarguraMm)));

        /// <summary>Quanto a viga do piso e a estrutura de baixo podem avançar sob o shaft, em cada direção: a distância do
        /// tubo à borda menos os 30 mm que ele guarda do obstáculo. São 20 mm no tamanho sugerido, em que o tubo fica a 50 mm
        /// da borda; mais num shaft maior e menos num mais justo.</summary>
        private (double NaLarguraMm, double NaProfundidadeMm) AvancoAceitoMm(DimensoesDoShaft dimensoes)
        {
            double Aceito(double doTuboABordaMm) => Math.Max(0, doTuboABordaMm - GradeDeRotas.FolgaDeObstaculoMm);
            var (naLarguraMm, naProfundidadeMm) = dimensoes.DoTuboABordaPorDirecaoMm(_prumadas);
            return (Aceito(naLarguraMm), Aceito(naProfundidadeMm));
        }

        private static IReadOnlyList<Prisma> DoPavimento(PavimentoLido pavimento, params CategoriaDoPrisma[] categorias) =>
            pavimento == null ? Array.Empty<Prisma>() : pavimento.Da(categorias);

        private static IEnumerable<(MotivoDeDescarte, string, RegiaoEmPlanta, bool)> Impedimentos(MotivoDeDescarte motivo,
            IEnumerable<Prisma> elementos, bool soNaDescida) => elementos.Select(e => (motivo, e.Referencia, e.Regiao, soNaDescida));

        // A abertura fica dentro do contorno de uma laje do piso, sem laje nenhuma no ponto.
        private bool NaAbertura(Ponto ponto) => _analisado.LajesDoPiso.Any(l => l.Regiao.ContemNoContorno(ponto)) &&
            !_analisado.LajesDoPiso.Any(l => l.Regiao.Contem(ponto));

        /// <summary>Os cantos, os meios dos lados e o centro.</summary>
        private static Ponto[] NovePontos(Ponto[] retangulo) => retangulo
            .Concat(retangulo.Select((canto, i) => Meio(canto, retangulo[(i + 1) % retangulo.Length])))
            .Append(Meio(retangulo[0], retangulo[2])).ToArray();

        private static Ponto Meio(Ponto a, Ponto b) => new Ponto((a.X + b.X) / 2, (a.Y + b.Y) / 2, 0);

        /// <summary>O retângulo do vão, alinhado ao lado maior e estendido para os dois lados só na perpendicular a ele.</summary>
        private static RegiaoEmPlanta FrenteDoVao(IReadOnlyList<Ponto> doVao)
        {
            // Um vértice no meio do lado maior não pode fazer o menor passar por maior.
            List<Ponto> contorno = FaceDeApoio.Cantos(doVao);
            int maior = Enumerable.Range(0, contorno.Count)
                .OrderByDescending(i => Medida.Horizontal(contorno[i], contorno[(i + 1) % contorno.Count])).First();
            Ponto origem = contorno[maior];
            Ponto aoLongo = Unitario(Vetor(origem, contorno[(maior + 1) % contorno.Count])).Value;
            Ponto atravessado = LocalDeShaft.Frente(aoLongo);
            var noLado = contorno.Select(p => Dot(Vetor(origem, p), aoLongo)).ToList();
            var naFrente = contorno.Select(p => Dot(Vetor(origem, p), atravessado)).ToList();
            Ponto Em(double ladoMm, double frenteMm) =>
                Somar(Somar(origem, aoLongo, ladoMm), atravessado, frenteMm);
            double atrasMm = naFrente.Min() - FrenteDoVaoMm, adianteMm = naFrente.Max() + FrenteDoVaoMm;
            return new RegiaoEmPlanta(new[]
                { Em(noLado.Min(), atrasMm), Em(noLado.Max(), atrasMm), Em(noLado.Max(), adianteMm), Em(noLado.Min(), adianteMm) });
        }
    }
}
