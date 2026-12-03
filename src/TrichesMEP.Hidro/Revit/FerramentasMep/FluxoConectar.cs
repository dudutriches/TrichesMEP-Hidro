using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Fluxos do Conectar (simples, alinhar e cadeias), do Alinhar 3D e do Desconectar (simples e tudo). Recusas saem como InvalidOperationException,
    /// que a <c>ExecucaoDeFerramenta</c> transforma em aviso; tudo que altera o modelo roda numa transação só.</summary>
    internal static class FluxoConectar
    {
        /// <summary>Fixo e móvel pedidos um a um. Os pré-selecionados acompanham o móvel. Sem <paramref name="ligar"/>
        /// (Alinhar 3D) só leva o conector do móvel até o do fixo.</summary>
        internal static void Executar(UIDocument ui, bool alinhar, bool ligar)
        {
            // Um Revit já aberto pode estar com o loader anterior, que só carrega a nova versão ao clicar.
            ServicoMangueiras.Iniciar(ui.Application.ActiveAddInId);
            Document d = ui.Document;
            var filtro = new FiltroMep(d, incluirAdaptativas: alinhar && ligar);
            var juntos = SelecaoMep.PreSelecao(ui, filtro);
            Element fixo = SelecaoMep.Pedir(ui, filtro, "Escolha o elemento fixo");
            Element movel = SelecaoMep.Pedir(ui, filtro, "Escolha o elemento que vai se mover");
            ElementId original = alinhar && ligar ? MangueiraAdaptativa.Identificar(movel)?.Corpo.Id ?? movel.Id : movel.Id;
            ElementId final = ExecutarElementos(d, fixo, movel, juntos.Select(e => e.Id).ToList(), alinhar, ligar);
            if (final != original)
                Dialogos.Aviso($"Mangueira conectada em um novo plano. A instância {original.IntegerValue} foi substituída pela {final.IntegerValue}.");
        }

        internal static ElementId ExecutarElementos(Document d, Element fixo, Element movel,
            ICollection<ElementId> acompanhantes, bool alinhar, bool ligar)
        {
            string nome = !ligar ? "Alinhar 3D" : alinhar ? "Conectar e alinhar" : "Conectar";
            if (alinhar && ligar)
            {
                var fixa = MangueiraAdaptativa.Identificar(fixo);
                var movida = MangueiraAdaptativa.Identificar(movel);
                if (fixa != null || movida != null)
                    return MangueiraAdaptativa.Conectar(d, fixo, fixa, movel, movida, acompanhantes);
            }
            string recusa = ValidacaoDeEscolha.DoisElementos(fixo.Id.IntegerValue, movel.Id.IntegerValue);
            if (recusa != null) throw new InvalidOperationException(recusa);

            var resultado = EscolhaDePar.Escolher(ConectoresRevit.Ler(fixo), ConectoresRevit.Ler(movel), ToleranciaMep.Graus(d),
                exigirOpostos: !alinhar && ligar);
            ParDeConectores par = resultado.Par ?? throw new InvalidOperationException(Texto(resultado.Motivo));
            Log.Info(nome + ": par " + fixo.Id.IntegerValue + "/" + par.Fixo.Id + " e " + movel.Id.IntegerValue + "/" + par.Movel.Id +
                ", distância " + par.DistanciaMm.ToString("0.#", CultureInfo.InvariantCulture) + " mm.");

            // O fixo nunca anda, mesmo pré-selecionado.
            var grupo = new HashSet<ElementId>(acompanhantes ?? Array.Empty<ElementId>()) { movel.Id };
            grupo.Remove(fixo.Id);
            var fixoAntes = new EstadoDoFixo(fixo);
            FamiliaEmPlano mangueira = alinhar && ligar ? FamiliaEmPlano.Identificar(movel) : null;
            if (alinhar && ligar && FamiliaEmPlano.Identificar(fixo) != null &&
                ConectoresRevit.Pontas(movel).Any(c => c.IsConnected))
                throw new InvalidOperationException("O elemento móvel já está ligado à rede. Escolha-o como fixo e selecione a mangueira como móvel.");

            int idPorta = par.Movel.Id;
            ElementId idMovel = movel.Id, reducao = ElementId.InvalidElementId;
            using (var operacao = new TransactionGroup(d, nome))
            {
                if (operacao.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não iniciou a operação.");
                bool mudarPlano = mangueira != null && mangueira.PrecisaDePlano(ConectoresRevit.DoRevit(fixo, par.Fixo.Id), idPorta);
                bool posicionada = false;
                if (mudarPlano)
                {
                    if (ConectoresRevit.Pontas(movel).Any(c => c.IsConnected))
                        throw new InvalidOperationException("A mangueira já tem uma ponta ligada. A mudança de plano alteraria essa ligação.");
                    posicionada = mangueira.TentarPosicionarNoProprioHost(fixo, par, grupo);
                }
                var falhas = new MontadorRamal.ErrosMontagem();
                OperacoesMep.EmTransacao(d, nome, () =>
                {
                    Connector destino = ConectoresRevit.DoRevit(fixo, par.Fixo.Id);
                    if (mudarPlano && !posicionada)
                    {
                        if (grupo.Count != 1)
                            throw new InvalidOperationException("Para recolocar a mangueira no plano do conector, selecione apenas a mangueira como móvel.");
                        Connector nova = mangueira.Recolocar(destino, idPorta, falhas);
                        idMovel = nova.Owner.Id;
                        idPorta = nova.Id;
                    }
                    else if (!posicionada)
                    {
                        if (alinhar) Girar(d, grupo, MovimentoMep.ParaOpor(par));
                        OperacoesMep.Mover(d, grupo, MovimentoMep.Translacao(par));
                    }
                    if (ligar) reducao = Ligar(d, fixo, par.Fixo.Id, d.GetElement(idMovel), idPorta);
                }, falhas);
                // A redução da conexão comum pode aparar a ponta livre do tubo fixo.
                if (mangueira != null || !(fixo is MEPCurve) || reducao == ElementId.InvalidElementId)
                    fixoAntes.Conferir();
                if (ligar) OperacoesMep.ConferirLigacao(d, fixo, par.Fixo.Id, d.GetElement(idMovel), idPorta, reducao,
                    exigirDiretaAlinhada: mangueira != null && reducao == ElementId.InvalidElementId);
                if (operacao.Assimilate() != TransactionStatus.Committed) throw new InvalidOperationException("O Revit reverteu a operação.");
            }
            return idMovel;
        }

        /// <summary>Usa a pré-seleção com dois ou mais elementos, ou pede a seleção; depois o fixo, entre eles. Liga os
        /// demais pela ordem de <see cref="CadeiaMep.Planejar"/>; quem fica sem par válido não se move.</summary>
        internal static void Cadeia(UIDocument ui, bool alinhar)
        {
            Document d = ui.Document;
            string nome = alinhar ? "Conectar e alinhar em cadeia" : "Conectar em cadeia";
            var selecionados = SelecaoMep.PreSelecao(ui);
            if (selecionados.Count < 2) selecionados = SelecaoMep.PedirVarios(ui, "Selecione os elementos da cadeia e clique em Concluir");
            if (selecionados.Count < 2) throw new InvalidOperationException("Selecione dois ou mais elementos para ligar em cadeia.");
            ui.Selection.SetElementIds(selecionados.Select(e => e.Id).ToList());
            var ids = new HashSet<int>(selecionados.Select(e => e.Id.IntegerValue));
            Element fixo = SelecaoMep.Pedir(ui, new FiltroEntre(ids), "Escolha, entre os selecionados, o elemento fixo");

            // Os já ligados ao fixo, direta ou indiretamente pela seleção, não se movem: entram na cadeia como fixos.
            var parados = new List<Element> { fixo };
            for (int i = 0; i < parados.Count; i++)
                parados.AddRange(selecionados.Where(e => !parados.Any(p => p.Id == e.Id) && Ligacoes(parados[i], e).Any()).ToList());
            var outros = selecionados.Where(e => !parados.Any(p => p.Id == e.Id))
                .Select(e => new ElementoMep(e.Id.IntegerValue, ConectoresRevit.Ler(e))).ToList();
            var passos = CadeiaMep.Planejar(parados.Select(e => new ElementoMep(e.Id.IntegerValue, ConectoresRevit.Ler(e))).ToList(), outros,
                ToleranciaMep.Graus(d), alinhar);
            if (passos.Count == 0) throw new InvalidOperationException("Nenhum elemento tem par de conectores livre para ligar à cadeia.");
            Log.Info(nome + ": " + passos.Count + " de " + outros.Count + " elementos ligados; ordem " +
                string.Join(", ", passos.Select(p => p.IdElemento)) + ".");

            OperacoesMep.EmTransacao(d, nome, () =>
            {
                foreach (var passo in passos)
                {
                    // Mover arrasta o que já está ligado ao elemento: giro e translação saem das posições atuais, não das planejadas.
                    d.Regenerate();
                    Element movel = d.GetElement(new ElementId(passo.IdElemento)), donoFixo = d.GetElement(new ElementId(passo.IdElementoFixo));
                    ConectorMep cf = ConectoresRevit.Ler(donoFixo).First(c => c.Id == passo.Par.Fixo.Id);
                    ConectorMep cm = ConectoresRevit.Ler(movel).First(c => c.Id == passo.Par.Movel.Id);
                    var par = new ParDeConectores(cf, cm, Vetor.Norma(Vetor.Subtrair(cm.OrigemMm, cf.OrigemMm)),
                        Vetor.Produto(Vetor.Unitario(cf.Direcao), Vetor.Unitario(cm.Direcao)));
                    // O giro é em torno da origem do conector do móvel, que por isso não muda antes da translação.
                    if (passo.Rotacao != null) Girar(d, new[] { movel.Id }, MovimentoMep.ParaOpor(par));
                    OperacoesMep.Mover(d, new[] { movel.Id }, MovimentoMep.Translacao(par));
                    Ligar(d, donoFixo, passo.Par.Fixo.Id, movel, passo.Par.Movel.Id);
                }
            });
        }

        /// <summary>Desliga o que liga um elemento ao outro; a geometria não muda.</summary>
        internal static void Desconectar(UIDocument ui)
        {
            Element primeiro = SelecaoMep.Pedir(ui, "Escolha o primeiro elemento");
            Element segundo = SelecaoMep.Pedir(ui, "Escolha o segundo elemento");
            string recusa = ValidacaoDeEscolha.DoisElementos(primeiro.Id.IntegerValue, segundo.Id.IntegerValue);
            if (recusa != null) throw new InvalidOperationException(recusa);
            Desligar(ui.Document, "Desconectar", Ligacoes(primeiro, segundo).ToList(), "Os elementos não estão ligados entre si.");
        }

        /// <summary>Usa a pré-seleção com dois ou mais elementos, ou pede a seleção; desliga todas as ligações entre eles.</summary>
        internal static void DesconectarTudo(UIDocument ui)
        {
            var selecionados = SelecaoMep.PreSelecao(ui);
            if (selecionados.Count < 2) selecionados = SelecaoMep.PedirVarios(ui, "Selecione os elementos a desconectar e clique em Concluir");
            if (selecionados.Count < 2) throw new InvalidOperationException("Selecione dois ou mais elementos para desconectar.");
            var ligacoes = selecionados.SelectMany((a, i) => selecionados.Skip(i + 1).SelectMany(b => Ligacoes(a, b))).ToList();
            Desligar(ui.Document, "Desconectar tudo", ligacoes, "Os elementos selecionados não estão ligados entre si.");
        }

        private static void Desligar(Document d, string nome, IReadOnlyList<(Connector A, Connector B)> ligacoes, string semLigacao)
        {
            if (ligacoes.Count == 0) throw new InvalidOperationException(semLigacao);
            Log.Info(nome + ": " + ligacoes.Count + " ligações desfeitas.");
            OperacoesMep.EmTransacao(d, nome, () => { foreach (var (a, b) in ligacoes) OperacoesMep.Desligar(a, b); });
        }

        /// <summary>Pares de pontas de <paramref name="a"/> e <paramref name="b"/> ligadas uma à outra.</summary>
        private static IEnumerable<(Connector A, Connector B)> Ligacoes(Element a, Element b) =>
            from ca in ConectoresRevit.Ler(a).Where(c => c.Ligado).Select(c => ConectoresRevit.DoRevit(a, c.Id))
            from cb in ConectoresRevit.Ler(b).Where(c => c.Ligado).Select(c => ConectoresRevit.DoRevit(b, c.Id))
            where ca.IsConnectedTo(cb)
            select (ca, cb);

        internal static string Texto(MotivoSemPar motivo) =>
            motivo == MotivoSemPar.MauAlinhamento ? "Os conectores não estão alinhados. Use Conectar e alinhar." :
            motivo == MotivoSemPar.DominioOuFormaDiferente ? "Os elementos têm conectores de tipos diferentes." :
            "Não há conectores livres para ligar.";

        private static void Girar(Document d, ICollection<ElementId> ids, Rotacao r)
        {
            if (Math.Abs(r.Radianos) > 1e-9) OperacoesMep.Girar(d, ids, r.PivoMm, r.Eixo, r.Radianos);
        }

        /// <summary>Regenera antes, para os conectores já estarem na posição nova.</summary>
        private static ElementId Ligar(Document d, Element fixo, int conectorFixo, Element movel, int conectorMovel)
        {
            d.Regenerate();
            return OperacoesMep.Ligar(d, ConectoresRevit.DoRevit(fixo, conectorFixo), ConectoresRevit.DoRevit(movel, conectorMovel));
        }

        /// <summary>Restringe o pedido do fixo aos elementos da cadeia.</summary>
        private sealed class FiltroEntre : ISelectionFilter
        {
            private readonly HashSet<int> _ids;

            internal FiltroEntre(HashSet<int> ids) { _ids = ids; }

            public bool AllowElement(Element elemento) => elemento != null && _ids.Contains(elemento.Id.IntegerValue);

            public bool AllowReference(Reference referencia, XYZ ponto) => false;
        }
    }
}
