using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Uma análise que terminou, com os níveis dela.</summary>
    internal sealed class Analise
    {
        internal Analise(IReadOnlyList<PrumadaDeEntrada> prumadas, ResultadoDaAnalise resultado, ElementId analisado, ElementId abaixo,
            IReadOnlyList<ElementId> plantas)
        {
            Prumadas = prumadas; Resultado = resultado; Analisado = analisado; Abaixo = abaixo; Plantas = plantas;
        }

        internal IReadOnlyList<PrumadaDeEntrada> Prumadas { get; }
        internal ResultadoDaAnalise Resultado { get; }
        internal ElementId Analisado { get; }
        /// <summary>Nulo sem pavimento de baixo.</summary>
        internal ElementId Abaixo { get; }
        /// <summary>O analisado e, de cima para baixo, os outros que a prumada atravessa: o nível do pavimento i de
        /// <see cref="CaminhoDaDescida.Pavimentos"/> está em i + 1.</summary>
        internal IReadOnlyList<ElementId> Plantas { get; }

        internal Analise Com(ResultadoDaAnalise resultado) => new Analise(Prumadas, resultado, Analisado, Abaixo, Plantas);
    }

    /// <summary>O Inserir marcados da janela: confere se a análise ainda vale, insere e põe o código nas linhas. A falha sai como
    /// <see cref="InvalidOperationException"/>, com o texto que diz se os shafts entraram ou não no modelo.</summary>
    internal sealed class InsercaoPelaJanela
    {
        private readonly Document _doc;
        private readonly JanelaShafts _janela;
        private readonly EstadoDeShafts _estado;
        private readonly PedidoDaSessao _pedidos;
        private LoteDoTipo _lote; // nulo sem os desvios

        internal InsercaoPelaJanela(Document doc, JanelaShafts janela, EstadoDeShafts estado, PedidoDaSessao pedidos)
        {
            _doc = doc; _janela = janela; _estado = estado; _pedidos = pedidos;
        }

        /// <summary>A que a lista mostra. A inserção usa as prumadas, o resultado e o nível dessa análise.</summary>
        internal Analise Analise { get; set; }

        /// <summary>O estudo de onde a transição analisada veio. Nulo fora de uma transição.</summary>
        internal EstudoDoTipo Tipo { get; set; }

        /// <summary>O modelo muda por obra da própria sessão: enquanto isso a análise e a leitura continuam valendo.</summary>
        internal bool Inserindo { get; private set; }

        /// <summary>Antes de inserir ou levar, confira também os vínculos que podem ter mudado sem aviso.</summary>
        internal bool ConferirAnalise()
        {
            if (_pedidos.AindaVale()) return true;
            _pedidos.Esquecer();
            return false;
        }

        /// <summary>Só roda no contexto da API.</summary>
        internal void Inserir()
        {
            var relogio = Stopwatch.StartNew();
            IReadOnlyList<ElementId> ids = null;
            InserirMarcados(ConferirAnalise, marcados => ids = _lote == null ? InserirNoNivel(marcados) : InserirLote(), () =>
            {
                Log.Info($"Analisar Shafts: {ids.Count} inseridos em {relogio.ElapsedMilliseconds} ms: {string.Join(", ", ids)}.");
                return ids.Select(id => FamiliaShaft.CodigoDe((FamilyInstance)_doc.GetElement(id))).ToList();
            });
        }

        private IReadOnlyList<ElementId> InserirNoNivel(IReadOnlyList<LocalAnalisado> marcados)
        {
            // Apagar o nível desatualiza a análise: se a sessão não percebeu, a recusa é a mesma.
            Level nivel = _doc.GetElement(Analise.Analisado) as Level
                ?? throw new InvalidOperationException(TextoDeShafts.AnaliseDesatualizada);
            return InsercaoDeShafts.Inserir(_doc, nivel, _pedidos.Fase, marcados, Analise.Prumadas, Analise.Resultado, _pedidos.Atende);
        }

        private IReadOnlyList<ElementId> InserirLote()
        {
            Level Nivel(int planta) => _doc.GetElement(Analise.Plantas[planta]) as Level;
            // A conferência vem antes da pergunta: o usuário não confirma o que seria recusado.
            var partes = _lote.Preparar(FamiliaShaft.Instancias(_doc).Select(FamiliaShaft.CodigoDe), FamiliaShaft.DoModelo(_doc), planta =>
                Nivel(planta) is Level nivel ? (ColetorDoPavimento.CotaMm(nivel), FamiliaShaft.Existentes(_doc, nivel))
                    : ((double?)null, new ShaftExistente[0]), _pedidos.NotasDe);
            if (!Dialogos.Perguntar(_lote.Pergunta, _lote.Pendente)) throw new OperationCanceledException();
            // A janela continua aberta atrás da pergunta.
            if (!_estado.PodeInserir) throw new InvalidOperationException(TextoDeShafts.AnaliseDesatualizada);
            return InsercaoDeShafts.InserirPartes(_doc, _pedidos.Fase, partes.Select(parte => (Nivel(parte.Planta), parte)).ToList());
        }

        /// <param name="aindaVale">Falso quando o modelo não é mais o da análise, embora o estado não saiba.</param>
        /// <param name="noModelo">Põe todos no modelo ou, na falha, nenhum.</param>
        /// <param name="codigos">Os que ficaram na família, na mesma ordem.</param>
        private void InserirMarcados(Func<bool> aindaVale, Action<IReadOnlyList<LocalAnalisado>> noModelo,
            Func<IReadOnlyList<string>> codigos)
        {
            List<LocalAnalisado> marcados = _janela.Marcados.Distinct().ToList();
            _lote = _janela.ComDesvios ? new LoteDoTipo(Analise.Resultado, marcados) : null;
            if (marcados.Count + (_lote?.Reservas.Count ?? 0) == 0) return; // o segundo clique: o primeiro já inseriu e desmarcou
            try
            {
                // Entre o clique e a vez do evento, o modelo ou uma escolha pode ter mudado.
                if (!_estado.PodeInserir || !aindaVale())
                {
                    _estado.Mudou();
                    throw new InvalidOperationException(TextoDeShafts.AnaliseDesatualizada);
                }
                Montando(() => noModelo(marcados));
            }
            catch (OperationCanceledException) { throw; } // o usuário respondeu Não: as marcas ficam
            catch (Exception ex)
            {
                if (!(ex is InvalidOperationException)) Log.Erro("Analisar Shafts: a inserção falhou.", ex);
                throw new InvalidOperationException(TextoDeShafts.DoNaoInserido(ex), ex);
            }

            try { MostrarInseridos(marcados, codigos()); }
            catch (Exception ex)
            {
                Log.Erro("Analisar Shafts: os shafts entraram, e a lista não foi atualizada.", ex);
                _estado.Mudou(); // com as marcas ainda na tela, outro clique os duplicaria
                throw new InvalidOperationException(
                    TextoDeShafts.DosInseridosForaDaLista(marcados.Count + (_lote?.Reservas.Count ?? 0)), ex);
            }
        }

        private void Montando(Action montar)
        {
            Inserindo = true;
            try { montar(); }
            finally { Inserindo = false; }
        }

        private void MostrarInseridos(IReadOnlyList<LocalAnalisado> locais, IReadOnlyList<string> codigos)
        {
            Tipo?.Receber(locais, codigos, Analise.Prumadas);
            Analise = Analise.Com(_lote?.Inserido(codigos) ?? Analise.Resultado.ComInseridos(
                Enumerable.Range(0, locais.Count).ToDictionary(i => locais[i], i => codigos[i])));
            _janela.AtualizarResultado(Analise.Resultado, _janela.Marcados); // o já inserido não aceita a marca
            _janela.MostrarMensagem(_lote?.Falta);
        }
    }
}
