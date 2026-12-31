using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Os pontos pertencem ao corpo adaptativo; cada conector pertence ao seu próprio terminal compartilhado.</summary>
    internal sealed class MangueiraAdaptativa
    {
        private const int QuantidadeDeApoios = 5;
        private readonly ElementId _clicado;
        internal FamilyInstance Corpo { get; }
        private MangueiraAdaptativa(FamilyInstance corpo, ElementId clicado) { Corpo = corpo; _clicado = clicado; }

        internal static MangueiraAdaptativa Identificar(Element clicado)
        {
            if (!(clicado is FamilyInstance fi)) return null;
            var corpo = fi.SuperComponent as FamilyInstance ?? fi;
            if (corpo.Category?.Id.IntegerValue != (int)BuiltInCategory.OST_GenericModel ||
                corpo.Symbol.Family.FamilyPlacementType != FamilyPlacementType.Adaptive ||
                string.IsNullOrEmpty(corpo.Symbol.LookupParameter(DadosDaMangueira.Referencia)?.AsString()) ||
                AdaptiveComponentInstanceUtils.GetInstancePlacementPointElementRefIds(corpo).Count != QuantidadeDeApoios) return null;
            return new MangueiraAdaptativa(corpo, fi.Id);
        }

        /// <summary>O corpo da mangueira e os terminais dele são uma peça só, qualquer que seja o selecionado.</summary>
        internal static ElementId IdDaPeca(Element e) => Identificar(e)?.Corpo.Id ?? e.Id;

        // As portas podem ter o mesmo Connector.Id por pertencerem a famílias distintas.
        // A posição na lista representa apenas o lado durante a escolha. Após regenerar, resolvemos o dono físico de novo.
        private Connector[] Portas()
        {
            var candidatas = Corpo.GetSubComponentIds().Select(Corpo.Document.GetElement).OfType<FamilyInstance>()
                .Where(f => f.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_PipeFitting)
                .SelectMany(ConectoresRevit.Pontas).Where(c => c.Shape == ConnectorProfileType.Round).ToList();
            var ordenadas = new Connector[2];
            foreach (Connector c in candidatas)
            {
                int lado = LadoDaPorta(c.Description, c.Owner.Name);
                if (lado < 0 || ordenadas[lado] != null) throw new InvalidOperationException("Os terminais físicos da mangueira não são unívocos.");
                ordenadas[lado] = c;
            }
            if (ordenadas.Any(c => c == null) || ordenadas[0].Owner.Id == ordenadas[1].Owner.Id)
                throw new InvalidOperationException("A mangueira de cinco pontos precisa de uma porta física fêmea e uma macho nos respectivos terminais compartilhados.");
            return ordenadas;
        }

        internal static int LadoDaPorta(string descricao, string tipo)
        {
            if (descricao == DadosDaMangueira.Femea) return 0;
            if (descricao == DadosDaMangueira.Macho) return 1;
            // Os terminais compartilhados da primeira versão guardavam o lado no nome do tipo.
            if (descricao != "Boca de gás Haenke") return -1;
            if (tipo?.StartsWith("Fêmea ", StringComparison.OrdinalIgnoreCase) == true) return 0;
            return tipo?.StartsWith("Macho ", StringComparison.OrdinalIgnoreCase) == true ? 1 : -1;
        }

        private IReadOnlyList<ConectorMep> ParaEscolha() => Portas().Select((c, lado) =>
            _clicado == Corpo.Id || _clicado == c.Owner.Id ? ConectoresRevit.Representar(c, lado) : null).Where(c => c != null).ToList();

        private static Connector Atual(Element e, MangueiraAdaptativa mangueira, int id) =>
            mangueira == null ? ConectoresRevit.DoRevit(e, id) : mangueira.Portas()[id];

        private void RemoverDoGrupo(HashSet<ElementId> grupo)
        {
            grupo.Remove(Corpo.Id);
            grupo.ExceptWith(Corpo.GetSubComponentIds());
            grupo.ExceptWith(AdaptiveComponentInstanceUtils.GetInstancePlacementPointElementRefIds(Corpo));
        }

        /// <summary><paramref name="quemAcompanha"/> pode perguntar ao usuário: roda depois das recusas que já dá para conhecer e antes de
        /// qualquer mudança no modelo.</summary>
        internal static void Conectar(Document d, Element fixo, MangueiraAdaptativa fixa, Element movel,
            MangueiraAdaptativa movida, Func<ICollection<ElementId>> quemAcompanha)
        {
            if (fixa != null && movida == null && ConectoresRevit.Pontas(movel).Any(c => c.IsConnected))
                throw new InvalidOperationException("O elemento móvel já está ligado à rede. Escolha-o como fixo e selecione a mangueira como móvel.");
            var par = ConectoresRevit.EscolherPar(fixa?.ParaEscolha() ?? ConectoresRevit.Ler(fixo),
                movida?.ParaEscolha() ?? ConectoresRevit.Ler(movel), exigirOpostos: false);
            var a = Atual(fixo, fixa, par.Fixo.Id);
            var b = Atual(movel, movida, par.Movel.Id);
            Log.Info($"Conectar e alinhar: par {a.Owner.Id}/{a.Id} e {b.Owner.Id}/{b.Id}; corpo adaptativo {movida?.Corpo.Id ?? fixa.Corpo.Id}.");

            Transform deslocamento = Transformacao(par);
            if (!deslocamento.IsIdentity)
            {
                if (movida == null) OperacoesMep.RecusarFixados(d, new[] { movel.Id });
                else movida.RecusarPresa();
            }

            var grupo = new HashSet<ElementId>(FluxoConectar.Acompanhantes(MovimentoMep.SaiDoLugar(par, alinhar: true), quemAcompanha));
            grupo.Remove(fixo.Id);
            grupo.Remove(movel.Id);
            fixa?.RemoverDoGrupo(grupo);
            movida?.RemoverDoGrupo(grupo);
            var fixos = (fixa == null ? new[] { fixo } : fixa.Portas().Select(c => c.Owner)).Select(e => new EstadoDoFixo(e)).ToArray();
            foreach (var estado in fixos) estado.RecusarAcompanhantes(grupo);
            if (movida == null) grupo.Add(movel.Id);
            var fixosEsperados = fixa?.Retrato(Transform.Identity);
            var esperados = movida?.Retrato(deslocamento);
            ElementId reducao = ElementId.InvalidElementId;
            using (var operacao = new TransactionGroup(d, "Conectar e alinhar"))
            {
                if (operacao.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não iniciou a operação.");
                OperacoesMep.EmTransacao(d, "Conectar e alinhar", () =>
                {
                    movida?.SincronizarFixacaoDasPontas();
                    if (movida != null && !deslocamento.IsIdentity)
                    {
                        // Só depois de sincronizar: as pontas que o próprio plugin fixou e estão soltas acabam de ser desafixadas.
                        if (movida.Apoios().Any(p => p.Pinned))
                            throw new InvalidOperationException("A mangueira ou seus pontos estão fixados, agrupados ou em montagem.");
                        // Preserva qualquer referência de hospedagem especificada ao colocar os pontos.
                        AdaptiveComponentInstanceUtils.MoveAdaptiveComponentInstance(movida.Corpo, deslocamento, false);
                    }
                    if (grupo.Count > 0 && !deslocamento.IsIdentity)
                        OperacoesMep.Posicionar(d, grupo, par, alinhar: true);
                    d.Regenerate();
                    esperados?.Conferir();
                    reducao = OperacoesMep.Ligar(d, Atual(fixo, fixa, par.Fixo.Id), Atual(movel, movida, par.Movel.Id));
                    d.Regenerate();
                    movida?.SincronizarFixacaoDasPontas();
                    fixa?.SincronizarFixacaoDasPontas();
                });
                foreach (var estado in fixos) estado.Conferir();
                fixosEsperados?.Conferir();
                esperados?.Conferir();
                a = Atual(fixo, fixa, par.Fixo.Id);
                b = Atual(movel, movida, par.Movel.Id);
                OperacoesMep.ConferirLigacao(d, a.Owner, a.Id, b.Owner, b.Id, reducao, exigirDiretaAlinhada: reducao == ElementId.InvalidElementId);
                if (operacao.Assimilate() != TransactionStatus.Committed) throw new InvalidOperationException("O Revit reverteu a ligação da mangueira.");
            }
        }

        private void RecusarPresa()
        {
            if (Corpo.Pinned || Corpo.GroupId != ElementId.InvalidElementId || Corpo.AssemblyInstanceId != ElementId.InvalidElementId)
                throw new InvalidOperationException("A mangueira ou seus pontos estão fixados, agrupados ou em montagem.");
            if (Portas().Any(c => c.IsConnected))
                throw new InvalidOperationException("O movimento alteraria a outra extremidade da mangueira, que já está ligada à rede.");
        }

        private static Transform Transformacao(ParDeConectores par)
        {
            var giro = MovimentoMep.ParaOpor(par);
            var movimento = Transform.CreateTranslation(MovimentoMep.Translacao(par).EmPes());
            if (Math.Abs(giro.Radianos) < 1e-9) return movimento;
            var eixo = new XYZ(giro.Eixo.X, giro.Eixo.Y, giro.Eixo.Z);
            return movimento.Multiply(Transform.CreateRotationAtPoint(eixo, giro.Radianos, giro.PivoMm.EmPes()));
        }

        private ReferencePoint[] Apoios() => AdaptiveComponentInstanceUtils.GetInstancePlacementPointElementRefIds(Corpo)
            .Select(id => (ReferencePoint)Corpo.Document.GetElement(id)).ToArray();

        internal void SincronizarFixacaoDasPontas()
        {
            var referencia = Corpo.Symbol.LookupParameter(DadosDaMangueira.Referencia)?.AsString();
            if (referencia?.StartsWith("TFINOXG-", StringComparison.OrdinalIgnoreCase) != true) return;
            var portas = Portas();
            var apoios = Apoios();
            FixacaoDasPontas.Sincronizar(Corpo, apoios[0], portas[0].IsConnected, apoios[QuantidadeDeApoios - 1], portas[1].IsConnected);
        }

        private FormaEsperada Retrato(Transform t) => new FormaEsperada(this, t);

        private sealed class FormaEsperada
        {
            private readonly MangueiraAdaptativa _familia;
            private readonly XYZ[] _apoios, _centros, _direcoes;

            internal FormaEsperada(MangueiraAdaptativa familia, Transform t)
            {
                _familia = familia;
                _apoios = familia.Apoios().Select(p => t.OfPoint(p.Position)).ToArray();
                var portas = familia.Portas();
                _centros = portas.Select(c => t.OfPoint(c.Origin)).ToArray();
                _direcoes = portas.Select(c => t.OfVector(c.CoordinateSystem.BasisZ)).ToArray();
            }

            internal void Conferir()
            {
                var apoios = _familia.Apoios();
                var portas = _familia.Portas();
                if (apoios.Length != QuantidadeDeApoios || apoios.Where((p, i) => p.Position.DistanceTo(_apoios[i]) > ToleranciaMep.PosicaoPes).Any() ||
                    portas.Where((c, i) => c.Origin.DistanceTo(_centros[i]) > ToleranciaMep.PosicaoPes ||
                        c.CoordinateSystem.BasisZ.AngleTo(_direcoes[i]) > ToleranciaMep.OrientacaoRad).Any())
                    throw new InvalidOperationException("A hospedagem ou a geometria dos cinco pontos impediu posicionar a mangueira conservando sua forma e seus bocais.");
            }
        }
    }
}
