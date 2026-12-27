using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Face vertical de um apoio, vista em planta. O lado de fora fica à direita de quem vai do início ao fim.</summary>
    internal sealed class FaceDeApoio
    {
        private readonly string _apoio;
        private readonly int _indice;
        private readonly Ponto _inicio, _direcao, _paraFora;
        private readonly double _antesMm, _depoisMm;

        private FaceDeApoio(Prisma apoio, int indice, Ponto inicio, Ponto fim, IReadOnlyList<Ponto> cantos)
        {
            _apoio = apoio.Referencia; EhPilar = apoio.Categoria == CategoriaDoPrisma.Pilar;
            _indice = indice; _inicio = inicio;
            ComprimentoMm = Medida.Horizontal(inicio, fim);
            _direcao = Unitario(Vetor(inicio, fim)).Value;
            _paraFora = LocalDeShaft.Frente(_direcao);
            if (!EhPilar) return;
            // Só prolonga um lado reto que chega à quina, sem criar uma divisória maior que ele.
            double Lado(Ponto de, Ponto ate) => Math.Abs(Dot(Vetor(de, ate), _direcao)) <= Tolerancia
                ? Dot(Vetor(de, ate), _paraFora) : 0;
            _antesMm = Lado(cantos[(indice + cantos.Count - 1) % cantos.Count], inicio);
            _depoisMm = Lado(cantos[(indice + 2) % cantos.Count], fim);
        }

        internal double ComprimentoMm { get; }
        internal bool EhPilar { get; }
        internal string Apoio => _apoio;
        internal Ponto Inicio => _inicio;
        internal Ponto Direcao => _direcao;

        /// <summary>As faces do contorno externo do apoio.</summary>
        internal static IEnumerable<FaceDeApoio> De(Prisma apoio)
        {
            List<Ponto> cantos = Cantos(apoio.Regiao.Contorno);
            // Dois cantos quase no mesmo ponto não fazem uma face: ela não teria direção.
            return Enumerable.Range(0, cantos.Count).Select(i => (Indice: i, Inicio: cantos[i], Fim: cantos[(i + 1) % cantos.Count]))
                .Where(f => Medida.Horizontal(f.Inicio, f.Fim) > Tolerancia)
                .Select(f => new FaceDeApoio(apoio, f.Indice, f.Inicio, f.Fim, cantos));
        }

        /// <summary>O contorno em sentido anti-horário, sem vértice repetido ou alinhado: nenhum deles divide um lado.</summary>
        internal static List<Ponto> Cantos(IReadOnlyList<Ponto> contorno)
        {
            // O vértice mais distante do primeiro é sempre um canto. A partir dele, um vértice só sai se ele e todos os que
            // saíram desde o último canto ficam junto à linha entre esse canto e o próximo vértice: medido sozinho, cada
            // vértice de um arco de cordas curtas sairia, e o arco inteiro viraria uma face só.
            int partida = Enumerable.Range(0, contorno.Count)
                .OrderByDescending(i => Medida.Horizontal(contorno[0], contorno[i])).First();
            var cantos = new List<Ponto> { contorno[partida] };
            var desdeOCanto = new List<Ponto>();
            for (int i = 1; i < contorno.Count; i++)
            {
                Ponto canto = cantos[cantos.Count - 1], proximo = contorno[(partida + i + 1) % contorno.Count];
                desdeOCanto.Add(contorno[(partida + i) % contorno.Count]);
                if (desdeOCanto.All(v => Medida.Horizontal(v, Projetar(v, canto, proximo)) <= Tolerancia)) continue;
                cantos.Add(desdeOCanto[desdeOCanto.Count - 1]);
                desdeOCanto.Clear();
            }
            double areaDupla = 0;
            for (int i = 1; i + 1 < cantos.Count; i++)
                areaDupla += Cross(Vetor(cantos[0], cantos[i]), Vetor(cantos[0], cantos[i + 1]));
            if (areaDupla < 0) cantos.Reverse();
            return cantos;
        }

        /// <summary>O local encostado por fora, com o centro a esta distância do início da face.</summary>
        internal LocalDeShaft Local(double centroNaFaceMm, DimensoesDoShaft dimensoes, bool doUsuario) =>
            new LocalDeShaft(Em(centroNaFaceMm, dimensoes.ProfundidadeMm / 2), _direcao, dimensoes, _apoio, _indice, doUsuario);

        // Pela ponta estreita do pilar, a fila de tubos prolonga uma de suas laterais.
        internal IEnumerable<LocalDeShaft> Prolongamentos(DimensoesDoShaft dimensoes)
        {
            double sobra = ComprimentoMm - dimensoes.ProfundidadeMm;
            if (!EhPilar || sobra < -Medida.Epsilon || ComprimentoMm >= dimensoes.LarguraMm - Medida.Epsilon) yield break;
            double meio = dimensoes.ProfundidadeMm / 2;
            bool noInicio = _antesMm >= dimensoes.LarguraMm - Medida.Epsilon;
            if (noInicio)
                yield return new LocalDeShaft(Em(meio, dimensoes.LarguraMm / 2), new Ponto(-_paraFora.X, -_paraFora.Y, 0),
                    dimensoes, _apoio, _indice, false);
            if (_depoisMm >= dimensoes.LarguraMm - Medida.Epsilon && (!noInicio || sobra >= GeradorDeCandidatos.MesmaPosicaoMm))
                yield return new LocalDeShaft(Em(meio + sobra, dimensoes.LarguraMm / 2), _paraFora, dimensoes, _apoio, _indice, false);
        }

        /// <summary>Onde o clique cai em relação à face. A distância conta, na perpendicular, da borda do retângulo centrado
        /// no clique e, ao longo da face, do próprio clique: um shaft comprido clicado além da ponta não é puxado para ela.
        /// As duas distâncias vêm sem o ruído da conta, que não pode escolher a face.</summary>
        internal (double DistanciaMm, double AoPlanoMm, double AoLongoMm) Medir(Ponto clique, double profundidadeMm)
        {
            Ponto doInicio = Vetor(_inicio, clique);
            double aoLongoMm = Dot(doInicio, _direcao), aoPlanoMm = Math.Abs(Dot(doInicio, _paraFora));
            double alemDaPontaMm = Math.Max(0, Math.Max(-aoLongoMm, aoLongoMm - ComprimentoMm));
            double daBordaMm = Math.Max(0, aoPlanoMm - profundidadeMm / 2);
            return (Medida.SemRuido(Math.Sqrt(alemDaPontaMm * alemDaPontaMm + daBordaMm * daBordaMm)), Medida.SemRuido(aoPlanoMm),
                aoLongoMm);
        }

        /// <summary>De onde até onde, ao longo da face, a região limita o shaft na faixa dele: primeiro a região inteira, do
        /// primeiro ao último ponto na faixa, e depois cada lado de furo que entra nela, porque dentro do furo o shaft cabe.
        /// Vazio quando a região não entra na faixa.</summary>
        /// <param name="avanco">Quanto a região pode avançar sob o shaft sem impedir; negativo, quanto ela fica longe da borda
        /// dele.</param>
        internal IEnumerable<(double DeMm, double AteMm)> ExtensoesNaFaixa(RegiaoEmPlanta regiao, double profundidadeMm,
            (double NaLarguraMm, double NaProfundidadeMm) avanco)
        {
            // Os quatro limites da faixa. Ao longo da face, ela passa das pontas: a parede que encosta numa ponta entra, e a
            // estrutura que fica longe da borda também. Na profundidade, é o que Verificar conta como encostado: o retângulo
            // recuado, com a tolerância de Sobrepoe.
            const double recuoMm = GeradorDeCandidatos.RecuoDeContatoMm;
            double alemDaPontaMm = recuoMm + Math.Max(0, -avanco.NaLarguraMm);
            double inicioMm = -alemDaPontaMm, fimMm = ComprimentoMm + alemDaPontaMm;
            double frenteMm = recuoMm + avanco.NaProfundidadeMm - Tolerancia, fundoMm = profundidadeMm - frenteMm;
            // São faces × impedimentos: a caixa envolvente da região recusa aqui quase todos.
            Ponto[] faixa = { Em(inicioMm, frenteMm), Em(fimMm, frenteMm), Em(fimMm, fundoMm), Em(inicioMm, fundoMm) };
            if (!regiao.Sobrepoe(faixa)) yield break;
            IEnumerable<(double DeMm, double AteMm)> Recortes(IReadOnlyList<Ponto> borda) => borda
                .Select((ponto, i) => RecorteNaFaixa(ponto, borda[(i + 1) % borda.Count], inicioMm, fimMm, frenteMm, fundoMm))
                .Where(recorte => recorte.HasValue).Select(recorte => recorte.Value);

            double deMm = double.PositiveInfinity, ateMm = double.NegativeInfinity;
            // Sem lado da região por perto, a ponta da faixa ainda pode estar coberta por ela.
            if (regiao.ContemNoContorno(faixa[0]) || regiao.ContemNoContorno(faixa[3])) deMm = ateMm = inicioMm;
            if (regiao.ContemNoContorno(faixa[1]) || regiao.ContemNoContorno(faixa[2])) { deMm = Math.Min(deMm, fimMm); ateMm = fimMm; }
            foreach (var (doLadoMm, ateOLadoMm) in Recortes(regiao.Contorno))
            {
                deMm = Math.Min(deMm, doLadoMm); ateMm = Math.Max(ateMm, ateOLadoMm);
            }
            if (deMm <= ateMm) yield return (deMm, ateMm);
            foreach (var doFuro in regiao.Furos.SelectMany(Recortes)) yield return doFuro;
        }

        /// <summary>De onde até onde, ao longo da face, o lado de <paramref name="de"/> a <paramref name="ate"/> fica dentro da
        /// faixa. Nulo quando não entra nela.</summary>
        private (double DeMm, double AteMm)? RecorteNaFaixa(Ponto de, Ponto ate, double inicioMm, double fimMm, double frenteMm,
            double fundoMm)
        {
            Ponto a = Vetor(_inicio, de), b = Vetor(_inicio, ate);
            double aoLongoDeAMm = Dot(a, _direcao), aoLongoDoLadoMm = Dot(b, _direcao) - aoLongoDeAMm;
            double paraForaDeAMm = Dot(a, _paraFora), paraForaDoLadoMm = Dot(b, _paraFora) - paraForaDeAMm;
            // Frações do lado em que ele entra e sai da faixa, na profundidade.
            double entra = 0, sai = 1;
            if (Math.Abs(paraForaDoLadoMm) > Medida.Epsilon)
            {
                double naFrente = (frenteMm - paraForaDeAMm) / paraForaDoLadoMm, noFundo = (fundoMm - paraForaDeAMm) / paraForaDoLadoMm;
                entra = Math.Max(0, Math.Min(naFrente, noFundo)); sai = Math.Min(1, Math.Max(naFrente, noFundo));
            }
            else if (paraForaDeAMm < frenteMm || paraForaDeAMm > fundoMm) return null;
            if (entra > sai) return null;

            double umMm = aoLongoDeAMm + aoLongoDoLadoMm * entra, outroMm = aoLongoDeAMm + aoLongoDoLadoMm * sai;
            // Só o trecho do lado dentro da faixa: o braço de um U além da ponta não ocupa o vão antes dela.
            double deMm = Math.Max(inicioMm, Math.Min(umMm, outroMm)), ateMm = Math.Min(fimMm, Math.Max(umMm, outroMm));
            return deMm <= ateMm ? (deMm, ateMm) : ((double, double)?)null;
        }

        internal Ponto Em(double aoLongoMm, double paraForaMm) => Somar(Somar(_inicio, _direcao, aoLongoMm), _paraFora, paraForaMm);
    }
}
