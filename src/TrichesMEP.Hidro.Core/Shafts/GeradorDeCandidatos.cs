using System;
using System.Collections.Concurrent;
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
        internal const double ApoioEmbaixoMm = 100; // em cada direção, a partir da borda do shaft
        internal const double ParedeFinaMm = 60;
        internal static readonly FatoDoShaft NaAbertura =
            new FatoDoShaft(MotivoDoFato.AberturaExistente, "Abertura existente na laje. Confira se ela está livre.");
        internal const double RecuoDeContatoMm = 1; // encostar não é sobrepor
        // Mais perto que isto, duas posições são uma só: nenhuma delas bate no que limita a outra.
        internal const double MesmaPosicaoMm = RecuoDeContatoMm - Tolerancia;
        internal const double FrenteDoVaoMm = 600;
        // Até quanto a mais de profundidade o descarte confere, e de quanto em quanto.
        private const double ProfundidadeAMaisMm = 800, PassoDaProfundidadeMm = 50;

        private readonly PavimentoLido _analisado;
        private readonly IReadOnlyList<ShaftExistente> _sugeridos;
        private readonly IReadOnlyList<PrumadaDeEntrada> _prumadas;
        private readonly IReadOnlyList<FaceDeApoio> _faces, _facesDeSugestao; // só Meu ponto encosta em parede fina
        private readonly IReadOnlyList<FaceDeApoio> _pilares;
        private readonly IReadOnlyList<PecaLida> _pecas;
        private readonly ConcurrentDictionary<FaceDeApoio, List<RecuoNaFace>> _recuos = new();
        private readonly IReadOnlyList<Prisma> _paredesFinas;
        private readonly IReadOnlyList<Prisma> _paredesLevesAbaixo;
        private readonly IReadOnlyList<Prisma> _apoiosAbaixo; // nulo com destino ou sem pavimento de baixo: não avisa
        // Na ordem de MotivoDeDescarte: vale o primeiro que o local sobrepõe. O que só impede a descida dos tubos conta pela folga
        // deles, em DimensoesDoShaft.AvancoAceitoMm; os outros impedem o shaft inteiro, até a borda.
        private readonly IReadOnlyList<(MotivoDeDescarte Motivo, string Referencia, RegiaoEmPlanta Regiao, bool SoNaDescida)>
            _impedimentos;
        private readonly Lazy<IReadOnlyList<(MotivoDeDescarte Motivo, string Referencia, RegiaoEmPlanta Regiao, bool SoNaDescida)>>
            _impedimentosNoTipo;

        /// <param name="abaixo">Nulo quando não há pavimento inferior.</param>
        /// <param name="comDestino">Sem destino, a prumada continua descendo no pavimento de baixo, e o local sem apoio ali
        /// recebe aviso.</param>
        public GeradorDeCandidatos(PavimentoLido analisado, PavimentoLido abaixo, bool comDestino,
            IReadOnlyList<RegiaoEmPlanta> areasSemShaft, IReadOnlyList<ShaftExistente> existentes, IReadOnlyList<PrumadaDeEntrada> prumadas)
            : this(analisado, abaixo, comDestino, areasSemShaft, existentes, prumadas, null) { }

        internal GeradorDeCandidatos(PavimentoLido analisado, PavimentoLido abaixo, bool comDestino,
            IReadOnlyList<RegiaoEmPlanta> areasSemShaft, IReadOnlyList<ShaftExistente> existentes,
            IReadOnlyList<PrumadaDeEntrada> prumadas, IReadOnlyList<PecaLida> pecas)
        {
            _pecas = pecas ?? Array.Empty<PecaLida>();
            if (prumadas == null || prumadas.Count == 0)
                throw new ArgumentException("O shaft precisa de ao menos uma prumada.", nameof(prumadas));
            _analisado = analisado; _prumadas = prumadas;
            _sugeridos = existentes.Where(s => s.Situacao == SituacaoDoShaft.Sugerido).ToList();
            _faces = analisado.Apoios.SelectMany(FaceDeApoio.De).ToList();
            _facesDeSugestao = analisado.Apoios.Where(a => !EhParedeFina(a)).SelectMany(FaceDeApoio.De).ToList();
            _pilares = _facesDeSugestao.Where(f => f.EhPilar).ToList();
            _paredesFinas = analisado.Da(CategoriaDoPrisma.ParedeLeve).Where(EhParedeFina).ToList();
            _paredesLevesAbaixo = DoPavimento(abaixo, CategoriaDoPrisma.ParedeLeve);
            _apoiosAbaixo = comDestino ? null : abaixo?.Apoios;

            var escadas = analisado.Da(CategoriaDoPrisma.Escada).Concat(DoPavimento(abaixo, CategoriaDoPrisma.Escada));
            var obstaculos = analisado.Da(CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.ParedeLeve,
                CategoriaDoPrisma.NaoClassificado).Where(e => !EhParedeFina(e)).ToList();
            // Até o nível do analisado, para contar também a que cabe na espessura do piso. A viga só conta sem destino, quando a
            // prumada continua descendo: com ele, a rota é que passa por ela.
            var estruturaAbaixo = (abaixo?.EstruturaNoTeto ?? Array.Empty<Prisma>())
                .Where(e => !comDestino || e.Categoria != CategoriaDoPrisma.Viga);
            var vaos = analisado.Da(CategoriaDoPrisma.PortaOuJanela);
            IEnumerable<(MotivoDeDescarte, string, RegiaoEmPlanta, bool)> Frentes(double recuoMm) => vaos
                .Select(v => (MotivoDeDescarte.PortaOuJanela, v.Referencia, FrenteDeVao.De(v.Regiao.Contorno, recuoMm), false));
            _impedimentos = areasSemShaft.Select(a => (MotivoDeDescarte.AreaSemShaft, (string)null, a, false))
                .Concat(Impedimentos(MotivoDeDescarte.AreaSemShaft, escadas, soNaDescida: false))
                .Concat(Impedimentos(MotivoDeDescarte.Obstruido, obstaculos, soNaDescida: false))
                .Concat(Impedimentos(MotivoDeDescarte.Obstruido, analisado.VigasNoMeio, soNaDescida: true))
                .Concat(existentes.Where(s => s.Situacao == SituacaoDoShaft.Aprovado)
                    .Select(s => (MotivoDeDescarte.Obstruido, s.Codigo, new RegiaoEmPlanta(s.Retangulo), false)))
                .Concat(Frentes(recuoMm: 0))
                .Concat(Impedimentos(MotivoDeDescarte.VigaDoPiso, analisado.VigasDoPiso, soNaDescida: true))
                .Concat(Impedimentos(MotivoDeDescarte.EstruturaAbaixo, estruturaAbaixo, soNaDescida: true))
                // Encostado na estrutura, o shaft justo deixa o tubo perto demais dela. Na parede leve, ele só encosta.
                .Concat(Impedimentos(MotivoDeDescarte.SemFolga, obstaculos.Where(e => e.Categoria != CategoriaDoPrisma.ParedeLeve),
                    soNaDescida: true)).ToList();
            // No tipo, a posição de cada tubo só se conhece na descida. Aqui conta o retângulo inteiro.
            _impedimentosNoTipo = new Lazy<IReadOnlyList<(MotivoDeDescarte, string, RegiaoEmPlanta, bool)>>(() =>
                _impedimentos.Where(i => !i.SoNaDescida && i.Motivo != MotivoDeDescarte.PortaOuJanela)
                    .Concat(Frentes(CantosDoTipo.RecuoDoVaoMm)).ToList());
        }

        /// <summary>O comprimento da maior face em que <see cref="Gerar(DimensoesDoShaft)"/> procura lugar. Nulo sem nenhuma.</summary>
        internal double? MaiorFaceMm => _facesDeSugestao.Max(f => (double?)f.ComprimentoMm);

        /// <summary>Em cada face de apoio com comprimento para o shaft, um local em cada posição dela. A parede fina não conta
        /// como apoio.</summary>
        public IReadOnlyList<LocalDeShaft> Gerar(DimensoesDoShaft dimensoes) => Gerar(dimensoes, null, 0);

        /// <summary>Com os pontos do aparelho, só as faces ao alcance. Medir desconta metade da profundidade, e o shaft encostado
        /// na face ocupa a profundidade inteira de um lado dela.</summary>
        /// <param name="reservas">As que já ocupam o pavimento: na mesma face, a posição encostada em cada uma também entra.</param>
        internal IReadOnlyList<LocalDeShaft> Gerar(DimensoesDoShaft dimensoes, IReadOnlyList<Ponto> perto, double alcanceMm,
            IReadOnlyList<Ponto> eixos = null, IReadOnlyList<RegiaoEmPlanta> reservas = null)
        {
            bool lerEntorno = perto != null || eixos != null;
            var locais = new List<LocalDeShaft>();
            foreach (var face in _facesDeSugestao)
            {
                double alcance = lerEntorno && face.EhPilar ? Math.Max(dimensoes.LarguraMm, dimensoes.ProfundidadeMm)
                    : dimensoes.ProfundidadeMm;
                if (perto != null && !perto.Any(p => face.Medir(p, 2 * alcance).DistanciaMm <= alcanceMm)) continue;
                var recuos = lerEntorno ? Recuos(face) : null;
                foreach (double c in CentrosNaFaceMm(face, dimensoes, eixos, recuos, reservas))
                {
                    locais.Add(NaFace(face, c, dimensoes, recuos));
                }
                if (lerEntorno && face.EhPilar) locais.AddRange(face.Prolongamentos(dimensoes).Select(LerEnchimento));
            }
            return locais.AsReadOnly();
        }

        /// <summary>O shaft do modelo, com a face em que ele encosta. O que o usuário afastou das paredes fica solto.</summary>
        internal LocalDeShaft DoModelo(IReadOnlyList<Ponto> retangulo)
        {
            var solto = LocalDeShaft.De(retangulo);
            var naFace = DoUsuario(solto.Centro, solto.Dimensoes);
            return LerEnchimento(naFace.Coincide(retangulo) ? LocalDeShaft.De(retangulo, naFace.Apoio, naFace.Face) : solto);
        }

        internal LocalDeShaft LerEnchimento(LocalDeShaft local) =>
            local.ComEntorno(EnchimentoDePilar.Ler(local, _pilares));

        // Usa só as faces próximas e projeta nelas o centro dos vazios, sem gerar outra malha de rotas.
        internal IEnumerable<LocalDeShaft> JuntoAosVazios(Ponto origem, double alcanceMm, IReadOnlyList<Ponto> centros,
            DimensoesDoShaft dimensoes, double minimoMm)
        {
            foreach (var face in _facesDeSugestao)
            {
                if (face.Medir(origem, 2 * dimensoes.LarguraMm).DistanciaMm > alcanceMm) continue;
                if (face.EhPilar)
                    foreach (var lateral in face.Prolongamentos(dimensoes)) yield return LerEnchimento(lateral);
                var tamanho = CantosDoTipo.Tamanhos(dimensoes, minimoMm, face.ComprimentoMm).FirstOrDefault();
                if (tamanho == null) continue;
                double meia = tamanho.LarguraMm / 2;
                double limite = face.ComprimentoMm - meia;
                var pontos = centros.Append(origem).Select(p => face.Medir(p, 0).AoLongoMm)
                    .Select(s => Math.Max(meia, Math.Min(s, limite))).Append(meia).Append(limite);
                foreach (double centro in pontos.Select(Medida.SemRuido).Distinct())
                {
                    if (Medida.Horizontal(origem, face.Em(centro, tamanho.ProfundidadeMm / 2)) <= alcanceMm)
                        yield return NaFace(face, centro, tamanho, Recuos(face));
                }
            }
        }

        private LocalDeShaft NaFace(FaceDeApoio face, double centro, DimensoesDoShaft tamanho, List<RecuoNaFace> recuos)
        {
            var local = face.Local(centro, tamanho, false);
            if (recuos == null) return local;
            var recuo = recuos.FirstOrDefault(r => r.Ponta(centro, tamanho).HasValue);
            return local.ComEntorno(EnchimentoDePilar.Ler(local, _pilares), recuo, recuo?.Ponta(centro, tamanho));
        }

        // Projeta as duas bordas do apoio que falta ou do obstáculo que interrompe a descida na mesma face do tipo.
        internal IEnumerable<LocalDeShaft> AlinhadosNaParada(LocalDeShaft origem, DescidaReta descida, double alcanceMm)
        {
            var tamanho = origem.Dimensoes;
            double meia = tamanho.LarguraMm / 2;
            var barreira = descida.Caminho.Barreiras[descida.Vencidos];
            var motivo = descida.Obstaculo.Motivo;
            // Na esquadria, encosta a reserva no limite do vão inteiro. O recuo da descida serve só aos tubos.
            var regioes = motivo switch
            {
                MotivoDaDescida.LongeDaParede => barreira.Apoios,
                MotivoDaDescida.Porta or MotivoDaDescida.Janela => descida.Caminho.Pavimentos[descida.Vencidos - 1]
                    .Pavimento.Da(CategoriaDoPrisma.PortaOuJanela).Select(v => FrenteDeVao.De(v.Regiao.Contorno, 0)),
                _ => barreira.PertoDe(origem.Centro, alcanceMm + meia + tamanho.ProfundidadeMm)
                    .Where(r => r.Obstaculo.Motivo == motivo).Select(r => r.Regiao)
            };
            double margem = motivo == MotivoDaDescida.LongeDaParede ? ApoioEmbaixoMm : 0;
            foreach (var face in _facesDeSugestao.Where(f => f.Apoio == origem.Apoio))
            {
                double atual = face.Medir(origem.Centro, 0).AoLongoMm;
                if (!origem.Coincide(face.Local(atual, tamanho, false).Retangulo)) continue;
                var centros = regioes.SelectMany(r => face.ExtensoesNaFaixa(r, tamanho.ProfundidadeMm, (0, -margem)))
                    .SelectMany(faixa => new[] { faixa.DeMm - meia, faixa.AteMm + meia })
                    .Select(Medida.SemRuido).Distinct().OrderBy(x => x);
                foreach (double centro in centros)
                {
                    double deslocamento = Math.Abs(centro - atual);
                    if (centro < meia - Medida.Epsilon || centro + meia > face.ComprimentoMm + Medida.Epsilon ||
                        deslocamento < MesmaPosicaoMm || deslocamento > alcanceMm + Medida.Epsilon) continue;
                    yield return NaFace(face, centro, tamanho, Recuos(face));
                }
            }
        }

        // A mesma face atende todos os aparelhos e tamanhos de um pavimento.
        private List<RecuoNaFace> Recuos(FaceDeApoio face) =>
            _recuos.GetOrAdd(face, f => RecuoNaFace.Ler(f, _facesDeSugestao, _analisado, _pecas).ToList());

        /// <summary>O clique encosta numa face ao alcance, no primeiro lugar que não sobrepõe obstáculo nem área sem shaft e
        /// está à vista dele: antes os lugares que cobrem o clique, depois os outros. Sem nenhum, a área deixa de contar; sem
        /// nenhum ainda, fica o primeiro tentado. Longe de toda face, o shaft fica solto onde foi clicado, com a largura
        /// paralela à face mais próxima ou, sem apoio no pavimento, ao eixo X.</summary>
        public LocalDeShaft DoUsuario(Ponto clique, DimensoesDoShaft dimensoes)
        {
            List<LocalDeShaft> lugares = Tentativas(clique, dimensoes).ToList();
            if (lugares.Count == 0)
            {
                // Pela face, e não por um eixo do modelo: o mesmo prédio girado tem de dar o mesmo resultado.
                Ponto direcao = FacesPorDistancia(clique, dimensoes).Select(m => m.Face.Direcao).DefaultIfEmpty(new Ponto(1, 0, 0)).First();
                return new LocalDeShaft(clique, direcao, dimensoes, null, -1, doUsuario: true);
            }

            // Pela sobreposição, não pelo motivo de Verificar: fora da laje, a parede também desloca. A viga no meio do pavimento só
            // impede a descida, e não desloca nem esconde.
            List<RegiaoEmPlanta> DoMotivo(MotivoDeDescarte motivo) =>
                _impedimentos.Where(i => i.Motivo == motivo && !i.SoNaDescida).Select(i => i.Regiao).ToList();
            List<RegiaoEmPlanta> obstaculos = DoMotivo(MotivoDeDescarte.Obstruido), areas = DoMotivo(MotivoDeDescarte.AreaSemShaft);
            // O que está sob o clique não esconde lugar nenhum: clicar dentro da parede vale.
            List<RegiaoEmPlanta> escondem = obstaculos.Where(o => !o.Cobre(clique, RecuoDeContatoMm)).ToList();
            bool Sobre(LocalDeShaft lugar, List<RegiaoEmPlanta> regioes)
            {
                Ponto[] contato = lugar.Recuado(RecuoDeContatoMm, RecuoDeContatoMm);
                return regioes.Any(r => r.Sobrepoe(contato));
            }
            // Na borda também cobre: o clique pode estar preso numa face ou num canto.
            bool CobreOClique(LocalDeShaft lugar) => new RegiaoEmPlanta(lugar.Retangulo).Cobre(clique, RecuoDeContatoMm);

            List<LocalDeShaft> livres = lugares.Where(l => !Sobre(l, obstaculos) &&
                !escondem.Any(o => o.Sobrepoe(new[] { clique, l.Centro }))).ToList();
            // Sem dar a vez a quem cobre o clique, o shaft poderia ir para o outro lado da parede fina.
            return livres.OrderByDescending(CobreOClique).FirstOrDefault(l => !Sobre(l, areas)) ?? livres.FirstOrDefault() ?? lugares[0];
        }

        /// <summary>Só os motivos geométricos. As rotas e a queda são de quem analisa.</summary>
        public VerificacaoDoLocal Verificar(LocalDeShaft local) => Verificar(local, noTipo: false);

        internal VerificacaoDoLocal VerificarNoTipo(LocalDeShaft local, bool sugerirTamanho = true) =>
            Verificar(local, noTipo: true, sugerirTamanho: sugerirTamanho);

        /// <summary>Nula quando algo impede o lugar: o plano só fica com os livres e conta os motivos.
        /// O impedimento custa pouco e vem antes das lajes e dos avisos.</summary>
        internal VerificacaoDoLocal VerificarNoPlano(LocalDeShaft local, out MotivoDeDescarte motivo)
        {
            motivo = PrimeiroImpedimento(local).Motivo;
            if (motivo != MotivoDeDescarte.Nenhum) return null;
            var verificacao = Verificar(local, noTipo: false, sugerirTamanho: false);
            motivo = verificacao.Motivo;
            return motivo == MotivoDeDescarte.Nenhum ? verificacao : null;
        }

        private VerificacaoDoLocal Verificar(LocalDeShaft local, bool noTipo, bool sugerirTamanho = true)
        {
            var avanco = local.Dimensoes.AvancoAceitoMm(_prumadas);
            Ponto[] contato = local.Recuado(RecuoDeContatoMm, RecuoDeContatoMm);

            var fatos = new List<FatoDoShaft>();
            foreach (var armario in _pecas.Where(p => p.Tipo == TipoDePeca.Armario && p.Corpo.Sobrepoe(contato)))
            {
                string nome = armario.Referencia ?? "Armário";
                fatos.Add(new FatoDoShaft(MotivoDoFato.SobreArmario, armario == local.Recuo?.Armario
                    ? $"{nome} · Confira o espaço útil e o acesso com a marcenaria antes de ocupar o fundo."
                    : $"Sobreposição com {nome}. Confira a marcenaria."));
            }
            bool sobreALaje = _analisado.SobreOPiso(contato, aberturaConta: false);
            bool noContorno = sobreALaje || _analisado.SobreOPiso(contato, aberturaConta: true);
            if (noContorno && !sobreALaje) fatos.Add(NaAbertura);
            // Só a que entra no shaft: o justo encosta na parede leve, e a mesma parede continua embaixo.
            Ponto[] descidaNoShaft = local.Recuado(RecuoDeContatoMm + Math.Max(0, avanco.NaLarguraMm),
                RecuoDeContatoMm + Math.Max(0, avanco.NaProfundidadeMm));
            fatos.AddRange(_paredesLevesAbaixo.Where(p => p.Regiao.Sobrepoe(descidaNoShaft)).Select(p => new FatoDoShaft(
                MotivoDoFato.ParedeNaDescida, $"Parede no pavimento de baixo: {p.Referencia}. Combine com a arquitetura.")));
            fatos.AddRange(_analisado.LajesNoMeio.Where(l => l.Regiao.Sobrepoe(contato)).Select(l => new FatoDoShaft(
                MotivoDoFato.LajeNoMeio, $"Laje no meio do pavimento: {l.Referencia}. Combine o furo com a estrutura.")));
            if (local.Apoio == null) fatos.Add(new FatoDoShaft(MotivoDoFato.SoltoNoAmbiente, "Solto no ambiente: pede aval da ARQ"));
            fatos.AddRange(_paredesFinas.Where(p => p.Regiao.Sobrepoe(contato)).Select(p => new FatoDoShaft(
                MotivoDoFato.SobreParedeFina, $"Sobre parede fina: {p.Referencia}. Combine com a arquitetura.")));
            Ponto[] alcanceEmbaixo = local.Recuado(-ApoioEmbaixoMm, -ApoioEmbaixoMm);
            if (_apoiosAbaixo != null && !_apoiosAbaixo.Any(a => a.Regiao.Sobrepoe(alcanceEmbaixo)))
                fatos.Add(new FatoDoShaft(MotivoDoFato.SemApoioEmbaixo, "Sem pilar nem parede embaixo: a prumada fica solta no " +
                    "pavimento de baixo. Marque um destino ou combine com a arquitetura."));
            // Já inserido é só o que está no mesmo lugar: o que apenas sobrepõe continua livre para ser escolhido.
            string jaInserido = null;
            foreach (ShaftExistente sugerido in _sugeridos)
                if (local.Coincide(sugerido.Retangulo)) jaInserido = jaInserido ?? sugerido.Codigo;
                else if (local.Sobrepoe(sugerido.Retangulo)) fatos.Add(DoSobreposto(sugerido.Codigo));

            // Do lado de fora da fachada não há entreforro.
            string foraDe = !noContorno ? "laje do pavimento" : !_analisado.SobOTeto(contato) ? "laje do teto" : null;
            if (foraDe != null) return new VerificacaoDoLocal(MotivoDeDescarte.ForaDaLaje, foraDe, jaInserido, fatos);
            var impedimento = noTipo ? _impedimentosNoTipo.Value.FirstOrDefault(i => i.Regiao.Sobrepoe(contato))
                : PrimeiroImpedimento(local);
            var resolve = sugerirTamanho && impedimento.SoNaDescida ? TamanhoQueResolve(local, impedimento.Motivo) : default;
            return new VerificacaoDoLocal(impedimento.Motivo, impedimento.Referencia, jaInserido, fatos,
                tamanhoQueResolve: resolve.Tamanho, bastaAProfundidade: resolve.BastaAProfundidade,
                noMeioDoPavimento: impedimento.Motivo == MotivoDeDescarte.Obstruido && impedimento.SoNaDescida);
        }

        // O código pode estar vazio na família.
        private static FatoDoShaft DoSobreposto(string codigo) => new FatoDoShaft(MotivoDoFato.SobrepoeSugerido,
            $"Sobrepõe {(string.IsNullOrEmpty(codigo) ? "um shaft sugerido" : "o shaft sugerido " + codigo)}. Se este local vale, " +
            "marque o outro como Descartado.");

        /// <summary>Com o motivo Nenhum quando nada impede.</summary>
        private (MotivoDeDescarte Motivo, string Referencia, RegiaoEmPlanta Regiao, bool SoNaDescida) PrimeiroImpedimento(
            LocalDeShaft local)
        {
            var avanco = local.Dimensoes.AvancoAceitoMm(_prumadas);
            Ponto[] contato = local.Recuado(RecuoDeContatoMm, RecuoDeContatoMm);
            Ponto[] descida = local.Recuado(RecuoDeContatoMm + avanco.NaLarguraMm, RecuoDeContatoMm + avanco.NaProfundidadeMm);
            return _impedimentos.FirstOrDefault(i => i.Regiao.Sobrepoe(i.SoNaDescida ? descida : contato));
        }

        /// <summary>O tamanho que tira do caminho dos tubos a peça que só impede a descida. Nulo quando nenhum resolve.</summary>
        private (DimensoesDoShaft Tamanho, bool BastaAProfundidade) TamanhoQueResolve(LocalDeShaft local, MotivoDeDescarte motivo)
        {
            if (motivo == MotivoDeDescarte.SemFolga)
            {
                // Com a folga já até a borda, nas duas direções, nenhuma peça de fora do shaft fica perto do tubo. Da que está atrás,
                // basta a da profundidade, e a face pode não ter a largura das duas.
                DimensoesDoShaft comFolga = DimensoesDoShaft.MenorQueEncosta(_prumadas);
                return MaisFundoSemImpedimento(local, comFolga.ProfundidadeMm) is DimensoesDoShaft maisFundo ? (maisFundo, true)
                    : (comFolga, false);
            }
            for (double maisMm = PassoDaProfundidadeMm; maisMm <= ProfundidadeAMaisMm; maisMm += PassoDaProfundidadeMm)
                if (MaisFundoSemImpedimento(local, local.Dimensoes.ProfundidadeMm + maisMm) is DimensoesDoShaft maisFundo)
                    return (maisFundo, true);
            return default;
        }

        /// <summary>O tamanho com esta profundidade, quando o mesmo lugar passa com ele. Encostado na face, o shaft mais fundo leva os
        /// tubos para a frente, longe da peça que está atrás deles; com mais largura, eles continuam na mesma linha. Solto, ele cresce
        /// para os dois lados, e os tubos não saem do lugar.</summary>
        private DimensoesDoShaft MaisFundoSemImpedimento(LocalDeShaft local, double profundidadeMm)
        {
            // Para cima, ao milímetro: a profundidade conferida é a que o texto escreve.
            double maisMm = Math.Ceiling(Medida.SemRuido(profundidadeMm)) - local.Dimensoes.ProfundidadeMm;
            if (local.Apoio == null || maisMm <= 0) return null;
            LocalDeShaft maisFundo = local.MaisFundo(maisMm);
            Ponto[] contato = maisFundo.Recuado(RecuoDeContatoMm, RecuoDeContatoMm);
            return PrimeiroImpedimento(maisFundo).Motivo == MotivoDeDescarte.Nenhum &&
                _analisado.SobreOPiso(contato, aberturaConta: true) && _analisado.SobOTeto(contato) ? maisFundo.Dimensoes : null;
        }

        /// <summary>Os centros do shaft ao longo de uma face com comprimento para ele, do início ao fim: as duas pontas, rente
        /// a cada impedimento que entra na faixa do shaft e a cada lado de furo dele, de um lado e do outro, e os passos a um
        /// passo ou mais de toda posição rente. Assim, todo vão livre em que o shaft cabe tem um local encostado em cada lado.</summary>
        private List<double> CentrosNaFaceMm(FaceDeApoio face, DimensoesDoShaft dimensoes, IReadOnlyList<Ponto> eixos = null,
            IReadOnlyList<RecuoNaFace> recuos = null, IReadOnlyList<RegiaoEmPlanta> reservas = null)
        {
            double larguraMm = dimensoes.LarguraMm, sobraMm = face.ComprimentoMm - larguraMm;
            var inicios = new List<double>();
            if (sobraMm < -Medida.Epsilon) return inicios;

            var avancoNaDescida = dimensoes.AvancoAceitoMm(_prumadas);
            // Com folga, a mesma estrutura já limita o shaft antes, por Obstruido.
            bool justo = Math.Min(avancoNaDescida.NaLarguraMm, avancoNaDescida.NaProfundidadeMm) < 0;
            var rentes = new List<double>();
            foreach (var impedimento in _impedimentos.Where(i => justo || i.Motivo != MotivoDeDescarte.SemFolga))
            {
                var avanco = impedimento.SoNaDescida ? avancoNaDescida : (NaLarguraMm: 0, NaProfundidadeMm: 0);
                foreach (var (deMm, ateMm) in face.ExtensoesNaFaixa(impedimento.Regiao, dimensoes.ProfundidadeMm, avanco))
                    foreach (double inicioMm in new[] { deMm + avanco.NaLarguraMm - larguraMm, ateMm - avanco.NaLarguraMm })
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
            // As projeções podem cair entre dois passos. Mantém também os vizinhos e as posições rentes.
            void ProjetarInicio(double inicioMm)
            {
                if (inicioMm > 0 && inicioMm < sobraMm && inicios.All(i => Math.Abs(i - inicioMm) >= MesmaPosicaoMm))
                    inicios.Add(inicioMm);
            }
            if (recuos != null)
            {
                foreach (var recuo in recuos)
                {
                    if (!recuo.Ponta(recuo.InicioMm + larguraMm / 2, dimensoes).HasValue) continue;
                    ProjetarInicio(recuo.InicioMm);
                    ProjetarInicio(recuo.FimMm - larguraMm);
                }
                foreach (double inicioMm in EnchimentoDePilar.Inicios(face, _pilares, larguraMm)) ProjetarInicio(inicioMm);
            }
            if (eixos != null)
                foreach (double inicioMm in eixos.Select(p => face.Medir(p, 0).AoLongoMm - larguraMm / 2).OrderBy(x => x))
                    ProjetarInicio(inicioMm);
            foreach (var reserva in reservas ?? Array.Empty<RegiaoEmPlanta>())
            foreach (var (deMm, ateMm) in face.ExtensoesNaFaixa(reserva, dimensoes.ProfundidadeMm, (0, 0)))
            {
                ProjetarInicio(deMm - larguraMm);
                ProjetarInicio(ateMm);
            }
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
            // No empate, quando o retângulo cobre as duas faces da mesma parede, vale a do lado do clique; no canto exato, a
            // face em que cabe mais do shaft.
            .OrderBy(m => m.Clique.DistanciaMm).ThenBy(m => m.Clique.AoPlanoMm)
            .ThenByDescending(m => Medida.SemRuido(Math.Min(m.Face.ComprimentoMm, dimensoes.LarguraMm)));

        private static IReadOnlyList<Prisma> DoPavimento(PavimentoLido pavimento, params CategoriaDoPrisma[] categorias) =>
            pavimento == null ? Array.Empty<Prisma>() : pavimento.Da(categorias);

        private static IEnumerable<(MotivoDeDescarte, string, RegiaoEmPlanta, bool)> Impedimentos(MotivoDeDescarte motivo,
            IEnumerable<Prisma> elementos, bool soNaDescida) => elementos.Select(e => (motivo, e.Referencia, e.Regiao, soNaDescida));

        /// <summary>Parede leve de até 60 mm, como a que só fecha um shaft: ela muda com ele. A espessura é a largura do contorno
        /// na perpendicular ao lado maior; a parede em L ou em U conta como grossa.</summary>
        internal static bool EhParedeFina(Prisma elemento)
        {
            if (elemento.Categoria != CategoriaDoPrisma.ParedeLeve) return false;
            List<Ponto> cantos = FaceDeApoio.Cantos(elemento.Regiao.Contorno);
            var (origem, aoLongo) = LadoMaior(cantos);
            Ponto atravessado = LocalDeShaft.Frente(aoLongo);
            var naEspessura = cantos.Select(p => Dot(Vetor(origem, p), atravessado)).ToList();
            return naEspessura.Max() - naEspessura.Min() <= ParedeFinaMm + Medida.Epsilon;
        }

        /// <summary>O início e a direção do lado maior ou, entre lados iguais, do primeiro.</summary>
        /// <param name="cantos">De <see cref="FaceDeApoio.Cantos"/>: um vértice no meio do lado maior não pode fazer o menor passar
        /// por maior.</param>
        internal static (Ponto Inicio, Ponto Direcao) LadoMaior(List<Ponto> cantos)
        {
            int maior = Enumerable.Range(0, cantos.Count)
                .OrderByDescending(i => Medida.SemRuido(Medida.Horizontal(cantos[i], cantos[(i + 1) % cantos.Count]))).First();
            return (cantos[maior], Unitario(Vetor(cantos[maior], cantos[(maior + 1) % cantos.Count])).Value);
        }
    }
}
