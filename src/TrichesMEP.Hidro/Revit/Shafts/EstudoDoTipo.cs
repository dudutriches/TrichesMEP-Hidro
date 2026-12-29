using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>O estudo de onde os tubos da transição vieram: a lista, as marcas, os ajustes da janela e as escolhas na planta. Fica
    /// guardado para o usuário voltar a ele sem analisar de novo.</summary>
    internal sealed class EstudoDoTipo
    {
        private readonly JanelaShafts _janela;
        private readonly EscolhaNaVista _escolha;
        private readonly Analise _analise;
        private readonly IReadOnlyList<LocalAnalisado> _marcados;
        private readonly Action _ajustes;
        private readonly Func<bool> _escolhas, _leitura;
        private readonly List<OpcaoDeTransicao> _reservas = new List<OpcaoDeTransicao>();
        private readonly List<string> _codigos = new List<string>();

        /// <param name="leitura">Devolve à sessão a leitura do modelo. Falsa quando ela não vale mais.</param>
        internal EstudoDoTipo(JanelaShafts janela, EscolhaNaVista escolha, Analise analise, Func<bool> leitura)
        {
            _janela = janela; _escolha = escolha; _analise = analise; _leitura = leitura;
            _marcados = janela.Marcados;
            _ajustes = janela.GuardarAjustes();
            _escolhas = escolha.Guardar();
        }

        /// <summary>O modelo mudou por fora da sessão.</summary>
        internal bool Desatualizado { private get; set; }

        /// <summary>O que entrou no modelo pela transição. Nulo sem nada.</summary>
        internal string Inseridos => _codigos.Count == 0 ? null
            : (_codigos.Count == 1 ? "Inserido" : "Inseridos") + " na transição: " + string.Join(", ", _codigos) + ".";

        internal void Receber(IReadOnlyList<LocalAnalisado> locais, IReadOnlyList<string> codigos, IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            _codigos.AddRange(codigos);
            _reservas.AddRange(locais.Zip(codigos, (local, codigo) => _escolha.Transicao?.Inserida(local, codigo, prumadas))
                .Where(reserva => reserva != null));
        }

        /// <summary>Põe tudo de volta, com as reservas inseridas no plano. O que mudou por fora deixa a análise desatualizada.</summary>
        internal Analise Devolver()
        {
            bool mesmasEscolhas = _escolhas();
            _ajustes();
            bool atual = !Desatualizado && _leitura() && mesmasEscolhas;
            Analise analise = _analise.Com(_analise.Resultado.ComReservas(_reservas));
            _janela.VoltarAoTipo(analise.Resultado, _marcados, atual);
            return analise;
        }
    }
}
