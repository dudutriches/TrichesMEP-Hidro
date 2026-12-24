using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Onde um shaft pode ficar no pavimento: os locais encostados em pilar e parede, o ponto do usuário e os motivos
    /// geométricos de descarte. Não calcula rota.</summary>
    public sealed class GeradorDeCandidatos
    {
        private const double PassoNaFaceMm = 250;
        private const double EncostoDoUsuarioMm = 300;
        private const double RecuoDeContatoMm = 1; // encostar não é sobrepor
        private const double FrenteDoVaoMm = 600;

        private readonly PavimentoLido _analisado;
        private readonly IReadOnlyList<ShaftExistente> _existentes;
        private readonly IReadOnlyList<PrumadaDeEntrada> _prumadas;
        private readonly IReadOnlyList<Face> _faces;
        private readonly IReadOnlyList<Prisma> _paredesLevesAbaixo;
        // Na ordem de MotivoDeDescarte: vale o primeiro que o local sobrepõe.
        private readonly IReadOnlyList<(MotivoDeDescarte Motivo, string Referencia, RegiaoEmPlanta Regiao)> _impedimentos;

        /// <param name="abaixo">Nulo quando não há pavimento inferior.</param>
        public GeradorDeCandidatos(PavimentoLido analisado, PavimentoLido abaixo, IReadOnlyList<RegiaoEmPlanta> areasSemShaft,
            IReadOnlyList<ShaftExistente> existentes, IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            _analisado = analisado; _existentes = existentes; _prumadas = prumadas;
            _faces = analisado.Apoios.SelectMany(FacesDe).ToList();
            _paredesLevesAbaixo = DoPavimento(abaixo, CategoriaDoPrisma.ParedeLeve);

            var escadas = analisado.Da(CategoriaDoPrisma.Escada).Concat(DoPavimento(abaixo, CategoriaDoPrisma.Escada));
            var obstaculos = analisado.Da(CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.ParedeLeve,
                CategoriaDoPrisma.NaoClassificado);
            var estruturaAbaixo = DoPavimento(abaixo, CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural,
                CategoriaDoPrisma.NaoClassificado);
            _impedimentos = areasSemShaft.Select(a => (MotivoDeDescarte.AreaSemShaft, (string)null, a))
                .Concat(Impedimentos(MotivoDeDescarte.AreaSemShaft, escadas))
                .Concat(Impedimentos(MotivoDeDescarte.Obstruido, obstaculos))
                .Concat(existentes.Where(s => s.Situacao == SituacaoDoShaft.Aprovado)
                    .Select(s => (MotivoDeDescarte.Obstruido, s.Codigo, new RegiaoEmPlanta(s.Retangulo))))
                .Concat(analisado.Da(CategoriaDoPrisma.PortaOuJanela)
                    .Select(v => (MotivoDeDescarte.PortaOuJanela, v.Referencia, FrenteDoVao(v.Regiao.Contorno))))
                .Concat(Impedimentos(MotivoDeDescarte.VigaDoPiso, analisado.VigasDoPiso))
                .Concat(Impedimentos(MotivoDeDescarte.EstruturaAbaixo, estruturaAbaixo)).ToList();
        }

        /// <summary>Em cada face de apoio com comprimento para o shaft: nos dois cantos e a cada passo entre eles.</summary>
        public IReadOnlyList<LocalDeShaft> Gerar(DimensoesDoShaft dimensoes)
        {
            var locais = new List<LocalDeShaft>();
            foreach (Face face in _faces)
            {
                double sobraMm = face.ComprimentoMm - dimensoes.LarguraMm;
                if (sobraMm < -Medida.Epsilon) continue;
                for (double inicioMm = 0; inicioMm < sobraMm - Medida.Epsilon; inicioMm += PassoNaFaceMm)
                    locais.Add(face.Local(inicioMm + dimensoes.LarguraMm / 2, dimensoes, doUsuario: false));
                locais.Add(face.Local(face.ComprimentoMm - dimensoes.LarguraMm / 2, dimensoes, doUsuario: false));
            }
            return locais.AsReadOnly();
        }

        /// <summary>O clique encosta na face mais próxima, até o alcance; mais longe, o shaft fica solto onde foi clicado.</summary>
        public LocalDeShaft DoUsuario(Ponto clique, DimensoesDoShaft dimensoes)
        {
            var maisProxima = _faces.Select(f => (Face: f, Posicao: f.Medir(clique, dimensoes.ProfundidadeMm)))
                .Where(m => m.Posicao.DistanciaMm <= EncostoDoUsuarioMm)
                // No empate, quando o retângulo cobre as duas faces de uma parede fina, vale a do lado do clique.
                .OrderBy(m => m.Posicao.DistanciaMm).ThenBy(m => m.Posicao.AoPlanoMm).FirstOrDefault();
            if (maisProxima.Face == null) return new LocalDeShaft(clique, new Ponto(1, 0, 0), dimensoes, null, -1, doUsuario: true);

            // Em face mais curta que o shaft, o centro só não passa das pontas dela.
            double comprimentoMm = maisProxima.Face.ComprimentoMm;
            double margemMm = comprimentoMm >= dimensoes.LarguraMm - Medida.Epsilon ? dimensoes.LarguraMm / 2 : 0;
            double centroNaFaceMm = Math.Max(margemMm, Math.Min(comprimentoMm - margemMm, maisProxima.Posicao.AoLongoMm));
            return maisProxima.Face.Local(centroNaFaceMm, dimensoes, doUsuario: true);
        }

        /// <summary>Só os motivos geométricos. As rotas e a queda são de quem analisa.</summary>
        public VerificacaoDoLocal Verificar(LocalDeShaft local)
        {
            // Até 50 mm, o tubo fica longe da borda: o que avança sob o shaft até sobrar a folga do tubo não impede a descida.
            double avancoAceitoMm = Math.Max(0, Math.Min(DimensoesDoShaft.FolgaDoTuboMm, local.Dimensoes.DoTuboABordaMm(_prumadas))
                - GradeDeRotas.FolgaDeObstaculoMm);
            Ponto[] contato = local.Recuado(RecuoDeContatoMm), descida = local.Recuado(RecuoDeContatoMm + avancoAceitoMm);
            Ponto[] pontos = NovePontos(contato);

            var avisos = new List<string>();
            if (pontos.Any(NaAbertura)) avisos.Add("Abertura existente na laje");
            avisos.AddRange(_paredesLevesAbaixo.Where(p => p.Regiao.Sobrepoe(descida))
                .Select(p => "Parede no pavimento de baixo: " + p.Referencia));
            if (local.Apoio == null) avisos.Add("Solto no ambiente: pede aval da ARQ");
            string jaInserido = _existentes.FirstOrDefault(s => s.Situacao == SituacaoDoShaft.Sugerido &&
                Sobrepoe(s.Retangulo, contato))?.Codigo;

            // Do lado de fora da fachada não há entreforro.
            if (!pontos.All(p => _analisado.SobreOPiso(p) && _analisado.SobOTeto(p)))
                return new VerificacaoDoLocal(MotivoDeDescarte.ForaDaLaje, null, jaInserido, avisos.AsReadOnly());
            var impedimento = _impedimentos.FirstOrDefault(i =>
                i.Regiao.Sobrepoe(i.Motivo < MotivoDeDescarte.VigaDoPiso ? contato : descida));
            return new VerificacaoDoLocal(impedimento.Motivo, impedimento.Referencia, jaInserido, avisos.AsReadOnly());
        }

        private static IReadOnlyList<Prisma> DoPavimento(PavimentoLido pavimento, params CategoriaDoPrisma[] categorias) =>
            pavimento == null ? Array.Empty<Prisma>() : pavimento.Da(categorias);

        private static IEnumerable<(MotivoDeDescarte, string, RegiaoEmPlanta)> Impedimentos(MotivoDeDescarte motivo,
            IEnumerable<Prisma> elementos) => elementos.Select(e => (motivo, e.Referencia, e.Regiao));

        // A abertura fica dentro do contorno de uma laje do piso, sem laje nenhuma no ponto.
        private bool NaAbertura(Ponto ponto) => _analisado.LajesDoPiso.Any(l => l.Regiao.ContemNoContorno(ponto)) &&
            !_analisado.LajesDoPiso.Any(l => l.Regiao.Contem(ponto));

        /// <summary>Os cantos, os meios dos lados e o centro.</summary>
        private static Ponto[] NovePontos(Ponto[] retangulo) => retangulo
            .Concat(retangulo.Select((canto, i) => Meio(canto, retangulo[(i + 1) % retangulo.Length])))
            .Append(Meio(retangulo[0], retangulo[2])).ToArray();

        private static Ponto Meio(Ponto a, Ponto b) => new Ponto((a.X + b.X) / 2, (a.Y + b.Y) / 2, 0);

        /// <summary>O retângulo do vão, alinhado ao lado maior e estendido para os dois lados só na perpendicular a ele.</summary>
        private static RegiaoEmPlanta FrenteDoVao(IReadOnlyList<Ponto> contorno)
        {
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

        /// <summary>As faces do contorno externo, em sentido anti-horário. Vértice repetido ou alinhado não divide a face.</summary>
        private static IEnumerable<Face> FacesDe(Prisma apoio)
        {
            IReadOnlyList<Ponto> contorno = apoio.Regiao.Contorno;
            List<Ponto> distintos = contorno.Where((p, i) =>
                Medida.Horizontal(p, contorno[(i + contorno.Count - 1) % contorno.Count]) > Tolerancia).ToList();
            List<Ponto> cantos = distintos.Where((p, i) => Medida.Horizontal(p, Projetar(p,
                distintos[(i + distintos.Count - 1) % distintos.Count], distintos[(i + 1) % distintos.Count])) > Tolerancia).ToList();
            double areaDupla = 0;
            for (int i = 1; i + 1 < cantos.Count; i++)
                areaDupla += Cross(Vetor(cantos[0], cantos[i]), Vetor(cantos[0], cantos[i + 1]));
            if (areaDupla < 0) cantos.Reverse();
            return cantos.Select((canto, i) => new Face(apoio.Referencia, i, canto, cantos[(i + 1) % cantos.Count]));
        }

        /// <summary>Face vertical de um apoio, vista em planta. O lado de fora fica à direita de quem vai do início ao fim.</summary>
        private sealed class Face
        {
            private readonly string _apoio;
            private readonly int _indice;
            private readonly Ponto _inicio, _direcao, _paraFora;

            internal Face(string apoio, int indice, Ponto inicio, Ponto fim)
            {
                _apoio = apoio; _indice = indice; _inicio = inicio;
                ComprimentoMm = Medida.Horizontal(inicio, fim);
                _direcao = Unitario(Vetor(inicio, fim)).Value;
                _paraFora = LocalDeShaft.Frente(_direcao);
            }

            internal double ComprimentoMm { get; }

            /// <summary>O local encostado por fora, com o centro a esta distância do início da face.</summary>
            internal LocalDeShaft Local(double centroNaFaceMm, DimensoesDoShaft dimensoes, bool doUsuario) => new LocalDeShaft(
                Somar(Somar(_inicio, _direcao, centroNaFaceMm), _paraFora, dimensoes.ProfundidadeMm / 2),
                _direcao, dimensoes, _apoio, _indice, doUsuario);

            /// <summary>Onde o clique cai em relação à face. A distância conta, na perpendicular, da borda do retângulo centrado
            /// no clique e, ao longo da face, do próprio clique: um shaft comprido clicado além da ponta não é puxado para ela.</summary>
            internal (double DistanciaMm, double AoPlanoMm, double AoLongoMm) Medir(Ponto clique, double profundidadeMm)
            {
                Ponto doInicio = Vetor(_inicio, clique);
                double aoLongoMm = Dot(doInicio, _direcao), aoPlanoMm = Math.Abs(Dot(doInicio, _paraFora));
                double alemDaPontaMm = Math.Max(0, Math.Max(-aoLongoMm, aoLongoMm - ComprimentoMm));
                double daBordaMm = Math.Max(0, aoPlanoMm - profundidadeMm / 2);
                return (Math.Sqrt(alemDaPontaMm * alemDaPontaMm + daBordaMm * daBordaMm), aoPlanoMm, aoLongoMm);
            }
        }
    }
}
