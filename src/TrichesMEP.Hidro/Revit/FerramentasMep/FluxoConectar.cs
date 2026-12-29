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

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal enum OperacaoDeConexao { Conectar, ConectarAlinhar, Alinhar3D }

    /// <summary>Fluxos do Conectar (simples, alinhar e cadeias), do Alinhar 3D e do Desconectar (simples e tudo). Recusas saem como InvalidOperationException,
    /// que a <c>ExecucaoDeFerramenta</c> transforma em aviso; tudo que altera o modelo roda numa transação só.</summary>
    internal static class FluxoConectar
    {
        internal static string Titulo(OperacaoDeConexao operacao) => operacao switch
        {
            OperacaoDeConexao.Conectar => "Conectar",
            OperacaoDeConexao.ConectarAlinhar => "Conectar e alinhar",
            OperacaoDeConexao.Alinhar3D => "Alinhar 3D",
            _ => throw new ArgumentOutOfRangeException(nameof(operacao))
        };

        /// <summary>Fixo e móvel pedidos um a um. Com outras peças selecionadas, pergunta se elas acompanham o móvel. Alinhar 3D gira
        /// e leva o conector do móvel até o do fixo, sem ligar.</summary>
        internal static void Executar(UIDocument ui, OperacaoDeConexao operacao)
        {
            // Um Revit já aberto pode estar com o loader anterior, que só carrega a nova versão ao clicar.
            ServicoMangueiras.Iniciar(ui.Application.ActiveAddInId);
            Document d = ui.Document;
            var filtro = new FiltroMep(d, incluirAdaptativas: operacao == OperacaoDeConexao.ConectarAlinhar);
            var selecao = ui.Selection.GetElementIds();
            var daTubulacao = SelecaoMep.PreSelecao(ui, filtro);
            Element fixo = SelecaoMep.Pedir(ui, filtro, "Escolha o elemento fixo");
            Element movel = SelecaoMep.Pedir(ui, filtro, "Escolha o elemento que vai se mover");
            // O mesmo elemento nos dois cliques segue para a recusa de ExecutarPar.
            string giro = operacao == OperacaoDeConexao.Conectar && fixo.Id != movel.Id
                ? EscolhaDePar.PerguntaDeGiro(ConectoresRevit.Ler(fixo), ConectoresRevit.Ler(movel)) : null;
            if (giro != null) operacao = OperacaoDeConexao.ConectarAlinhar;
            ElementId original = movel.Id;
            ElementId final = ExecutarPar(d, fixo, movel, QuemAcompanha, operacao);
            if (final != original)
                Dialogos.Aviso($"Mangueira conectada em um novo plano. A instância {original.IntegerValue} foi substituída pela {final.IntegerValue}.");

            ICollection<ElementId> QuemAcompanha()
            {
                if (giro != null) Log.Info("Conectar: conectores desalinhados; oferecido Conectar e alinhar.");
                var outras = AcompanhantesDoMovel.Outras(daTubulacao.Select(IdDaPeca), IdDaPeca(fixo), IdDaPeca(movel))
                    .Select(id => new ElementId(id)).ToList();
                if (outras.Count > 0)
                    return PerguntarDasOutras(ui, operacao, giro, outras, selecao, selecao.Except(daTubulacao.Select(e => e.Id)).ToList());
                if (giro == null) return outras;
                bool aceito = Dialogos.Perguntar(giro);
                Log.Info("Conectar: giro " + (aceito ? "aceito." : "recusado pelo usuário."));
                if (!aceito) throw new OperationCanceledException();
                return outras;
            }
        }

        private static int IdDaPeca(Element e) => MangueiraAdaptativa.IdDaPeca(e).IntegerValue;

        /// <summary>As outras peças ficam realçadas enquanto a pergunta está na tela. Devolve as que acompanham o móvel; Cancelar encerra o comando.</summary>
        private static ICollection<ElementId> PerguntarDasOutras(UIDocument ui, OperacaoDeConexao operacao, string giro,
            ICollection<ElementId> outras, ICollection<ElementId> selecao, ICollection<ElementId> semTubulacao)
        {
            int Quantas(BuiltInCategory categoria) =>
                outras.Count(id => ui.Document.GetElement(id).Category?.Id.IntegerValue == (int)categoria);
            int tubos = Quantas(BuiltInCategory.OST_PipeCurves), conexoes = Quantas(BuiltInCategory.OST_PipeFitting);
            string alcance = AcompanhantesDoMovel.Alcance(tubos, conexoes, outras.Count - tubos - conexoes);
            Log.Info($"pedido: {Titulo(operacao)}, outras peças selecionadas: {string.Join(", ", outras)}.");
            var escolha = TaskDialogResult.Cancel;
            try
            {
                ui.Selection.SetElementIds(outras);
                using (var dialogo = CriarDialogo(giro, alcance, operacao != OperacaoDeConexao.Conectar, outras.Count)) escolha = dialogo.Show();
            }
            finally
            {
                // Com as outras ainda selecionadas, o Conectar seguinte repetiria a pergunta.
                ui.Selection.SetElementIds(escolha == TaskDialogResult.CommandLink1 ? semTubulacao : selecao);
            }
            bool soOEscolhido = escolha == TaskDialogResult.CommandLink1, todas = escolha == TaskDialogResult.CommandLink2;
            Log.Info($"{Titulo(operacao)}, escolha: {(soOEscolhido ? "só o elemento escolhido" : todas ? "também as outras peças" : "cancelar")}.");
            if (!soOEscolhido && !todas) throw new OperationCanceledException();
            return todas ? outras : Array.Empty<ElementId>();
        }

        private static TaskDialog CriarDialogo(string giro, string alcance, bool alinhar, int outras)
        {
            var dialogo = new TaskDialog(Dialogos.TituloPadrao)
            {
                Id = "TrichesMEPHidro_Conectar_OutrasPecas",
                TitleAutoPrefix = false,
                MainInstruction = AcompanhantesDoMovel.Pergunta(giro, alinhar, outras),
                MainContent = alcance,
                CommonButtons = TaskDialogCommonButtons.Cancel,
                AllowCancellation = true,
                DefaultButton = TaskDialogResult.Cancel
            };
            dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, AcompanhantesDoMovel.SoOEscolhido(alinhar));
            dialogo.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, AcompanhantesDoMovel.TambemAsOutras(alinhar, outras));
            return dialogo;
        }

        internal static ElementId ExecutarElementos(Document d, Element fixo, Element movel,
            ICollection<ElementId> acompanhantes, OperacaoDeConexao operacao) =>
            ExecutarPar(d, fixo, movel, () => acompanhantes ?? Array.Empty<ElementId>(), operacao);

        /// <summary>Sem movimento, as outras peças ficam onde estão em qualquer resposta, e não há o que perguntar.</summary>
        internal static ICollection<ElementId> Acompanhantes(bool move, Func<ICollection<ElementId>> quemAcompanha) =>
            move ? quemAcompanha() : Array.Empty<ElementId>();

        /// <summary><paramref name="quemAcompanha"/> pode perguntar ao usuário: roda depois das recusas que já dá para conhecer e antes de
        /// qualquer mudança no modelo.</summary>
        private static ElementId ExecutarPar(Document d, Element fixo, Element movel,
            Func<ICollection<ElementId>> quemAcompanha, OperacaoDeConexao operacao)
        {
            string nome = Titulo(operacao);
            ElementId idMovel = movel.Id;
            bool conectarAlinhar = operacao == OperacaoDeConexao.ConectarAlinhar;
            bool alinhar = operacao != OperacaoDeConexao.Conectar;
            bool ligar = operacao != OperacaoDeConexao.Alinhar3D;
            string recusa = ValidacaoDeEscolha.DoisElementos(IdDaPeca(fixo), IdDaPeca(movel));
            if (recusa != null) throw new InvalidOperationException(recusa);
            if (conectarAlinhar)
            {
                var fixa = MangueiraAdaptativa.Identificar(fixo);
                var movida = MangueiraAdaptativa.Identificar(movel);
                if (fixa != null || movida != null)
                {
                    MangueiraAdaptativa.Conectar(d, fixo, fixa, movel, movida, quemAcompanha);
                    return idMovel;
                }
            }

            var par = ConectoresRevit.EscolherPar(ConectoresRevit.Ler(fixo), ConectoresRevit.Ler(movel),
                exigirOpostos: operacao == OperacaoDeConexao.Conectar);
            Log.Info(nome + ": par " + fixo.Id.IntegerValue + "/" + par.Fixo.Id + " e " + movel.Id.IntegerValue + "/" + par.Movel.Id +
                ", distância " + par.DistanciaMm.ToString("0.#", CultureInfo.InvariantCulture) + " mm.");

            FamiliaEmPlano mangueira = conectarAlinhar ? FamiliaEmPlano.Identificar(movel) : null;
            if (conectarAlinhar && FamiliaEmPlano.Identificar(fixo) != null &&
                ConectoresRevit.Pontas(movel).Any(c => c.IsConnected))
                throw new InvalidOperationException("O elemento móvel já está ligado à rede. Escolha-o como fixo e selecione a mangueira como móvel.");
            int idPorta = par.Movel.Id;
            bool mudarPlano = mangueira != null && mangueira.PrecisaDePlano(ConectoresRevit.DoRevit(fixo, par.Fixo.Id), idPorta);
            if (mudarPlano && ConectoresRevit.Pontas(movel).Any(c => c.IsConnected))
                throw new InvalidOperationException("A mangueira já tem uma ponta ligada. A mudança de plano alteraria essa ligação.");
            OperacoesMep.RecusarFixados(d, new[] { movel.Id });

            // O fixo nunca anda, mesmo pré-selecionado.
            var grupo = new HashSet<ElementId>(Acompanhantes(mudarPlano || MovimentoMep.SaiDoLugar(par, alinhar), quemAcompanha)) { movel.Id };
            grupo.Remove(fixo.Id);
            OperacoesMep.RecusarFixados(d, grupo);
            var fixoAntes = new EstadoDoFixo(fixo);
            fixoAntes.RecusarAcompanhantes(grupo.Where(id => id != movel.Id));

            ElementId reducao = ElementId.InvalidElementId;
            using (var transacoes = new TransactionGroup(d, nome))
            {
                if (transacoes.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não iniciou a operação.");
                bool posicionada = mudarPlano && mangueira.TentarPosicionarNoProprioHost(fixo, par, grupo);
                // Erro do Revit vai ao diálogo nativo, salvo na mangueira em plano, que depende da reversão silenciosa e do PlanoDeColocacao.
                var falhas = new ErrosMontagem(dialogoDoRevit: mangueira == null);
                OperacoesMep.EmTransacao(d, nome, () =>
                {
                    Connector destino = ConectoresRevit.DoRevit(fixo, par.Fixo.Id);
                    if (mudarPlano && !posicionada)
                    {
                        if (grupo.Count != 1)
                            throw new InvalidOperationException("Para mudar para o plano do conector, a mangueira não pode levar outras peças. " +
                                "Repita o comando e escolha “" + AcompanhantesDoMovel.SoOEscolhido(alinhar) + "”.");
                        Connector nova = mangueira.Recolocar(destino, idPorta, falhas);
                        idMovel = nova.Owner.Id;
                        idPorta = nova.Id;
                    }
                    else if (!posicionada)
                    {
                        OperacoesMep.Posicionar(d, grupo, par, alinhar);
                    }
                    if (ligar) reducao = Ligar(d, fixo, par.Fixo.Id, d.GetElement(idMovel), idPorta);
                }, falhas);
                // A redução da conexão comum pode aparar a ponta livre do tubo fixo.
                if (mangueira != null || !(fixo is MEPCurve) || reducao == ElementId.InvalidElementId)
                    fixoAntes.Conferir();
                if (ligar) OperacoesMep.ConferirLigacao(d, fixo, par.Fixo.Id, d.GetElement(idMovel), idPorta, reducao,
                    exigirDiretaAlinhada: mangueira != null && reducao == ElementId.InvalidElementId);
                if (transacoes.Assimilate() != TransactionStatus.Committed) throw new InvalidOperationException("O Revit reverteu a operação.");
            }
            return idMovel;
        }

        /// <summary>Usa a pré-seleção com dois ou mais elementos, ou pede a seleção; depois o fixo, entre eles. Liga os
        /// demais pela ordem de <see cref="CadeiaMep.Planejar"/>; quem fica sem par válido não se move.</summary>
        internal static void Cadeia(UIDocument ui, bool alinhar)
        {
            Document d = ui.Document;
            string nome = alinhar ? "Conectar e alinhar em cadeia" : "Conectar em cadeia";
            var selecionados = SelecaoMep.SelecionarPeloMenosDois(ui, "Selecione os elementos da cadeia e clique em Concluir",
                "Selecione dois ou mais elementos para ligar em cadeia.");
            ui.Selection.SetElementIds(selecionados.Select(e => e.Id).ToList());
            var ids = new HashSet<int>(selecionados.Select(e => e.Id.IntegerValue));
            Element fixo = SelecaoMep.Pedir(ui, new FiltroEntre(ids), "Escolha, entre os selecionados, o elemento fixo");

            // Os já ligados ao fixo não se movem; cada subconjunto solto pré-ligado anda e gira como corpo rígido.
            var componentes = ComponentesConexos(selecionados);
            var parados = componentes.First(g => g.Any(e => e.Id == fixo.Id));
            var gruposMoveis = componentes.Where(g => g != parados).ToList();
            var grupoPorId = gruposMoveis.SelectMany(g =>
            {
                ICollection<ElementId> idsDoGrupo = g.Select(e => e.Id).ToArray();
                return g.Select(e => (Id: e.Id.IntegerValue, Grupo: idsDoGrupo));
            }).ToDictionary(x => x.Id, x => x.Grupo);
            var passos = CadeiaMep.Planejar(
                parados.Select(e => new ElementoMep(e.Id.IntegerValue, ConectoresRevit.Ler(e))).ToList(),
                gruposMoveis.Select(g => (IReadOnlyList<ElementoMep>)g.Select(e =>
                    new ElementoMep(e.Id.IntegerValue, ConectoresRevit.Ler(e))).ToList()).ToList(),
                EscolhaDePar.ToleranciaDoConectarGraus, alinhar);
            if (passos.Count == 0) throw new InvalidOperationException("Nenhum elemento tem par de conectores livre para ligar à cadeia.");
            Log.Info(nome + ": " + passos.Count + " de " + gruposMoveis.Count + " subconjuntos ligados; ordem " +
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
                    var par = ParDeConectores.Medir(cf, cm);
                    // O giro é em torno da origem do conector do móvel, que por isso não muda antes da translação.
                    OperacoesMep.Posicionar(d, grupoPorId[passo.IdElemento], par, alinhar);
                    Ligar(d, donoFixo, passo.Par.Fixo.Id, movel, passo.Par.Movel.Id);
                }
            }, new ErrosMontagem(dialogoDoRevit: true));
        }

        private static List<List<Element>> ComponentesConexos(IReadOnlyList<Element> elementos)
        {
            var visitados = new HashSet<int>();
            var grupos = new List<List<Element>>();
            foreach (var origem in elementos)
            {
                if (!visitados.Add(origem.Id.IntegerValue)) continue;
                var grupo = new List<Element> { origem };
                for (int i = 0; i < grupo.Count; i++)
                foreach (var candidato in elementos)
                    if (Ligacoes(grupo[i], candidato).Any() && visitados.Add(candidato.Id.IntegerValue))
                        grupo.Add(candidato);
                grupos.Add(grupo);
            }
            return grupos;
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
            var selecionados = SelecaoMep.SelecionarPeloMenosDois(ui, "Selecione os elementos a desconectar e clique em Concluir",
                "Selecione dois ou mais elementos para desconectar.");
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
            from ca in ConectoresRevit.Pontas(a).Where(c => c.IsConnected)
            from cb in ConectoresRevit.Pontas(b).Where(c => c.IsConnected)
            where ca.IsConnectedTo(cb)
            select (ca, cb);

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
