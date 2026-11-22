using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class ColunaVentilacao
    {
        public ColunaVentilacao(int id, Ponto baseMm, double topoMm, double dnMm)
        { Id = id; BaseMm = baseMm; TopoMm = topoMm; DnMm = dnMm; }
        public int Id { get; }
        public Ponto BaseMm { get; }
        public double TopoMm { get; }
        public double DnMm { get; }
    }

    public static class EncaminhamentoVentilacao
    {
        // Limite da pesquisa local de colunas para estas prévias, em mm.
        public const double AlcanceMm = 6000;

        public static AlternativaSanitaria Propor(AlternativaSanitaria alternativa, double? topoAparelhosMm,
            IReadOnlyList<ColunaVentilacao> colunas)
        {
            var trechos = alternativa.Trechos.ToList();
            var pendencias = alternativa.Pendencias.ToList();
            if (!Medida.Finito(topoAparelhosMm))
            {
                pendencias.Add("A cota de pelo menos um aparelho está indisponível. Defina a altura de transbordamento antes de ligar a ventilação à coluna.");
                return new AlternativaSanitaria(alternativa.Nome, trechos, pendencias);
            }
            var ventilacao = trechos.Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao).ToArray();
            var origens = new HashSet<Ponto>(ventilacao.Select(t => t.InicioMm));
            var esperas = ventilacao.Where(t => !origens.Contains(t.FimMm)).ToArray();
            var ultimaLigacao = new Dictionary<int, double>();
            int propostas = 0;
            foreach (var espera in esperas)
            {
                var a = espera.FimMm;
                double perna = 2 * espera.DnMm;
                foreach (var coluna in colunas.Where(c => c.DnMm + TracadoRamal.ToleranciaDeDnMm >= espera.DnMm)
                    .OrderBy(c => RotaRamal.Horizontal(a, c.BaseMm)).ThenBy(c => c.Id))
                {
                    double comprimento = RotaRamal.Horizontal(a, coluna.BaseMm);
                    if (comprimento < 2 * perna || comprimento > AlcanceMm) continue;
                    // 150 mm acima do maior aparelho antes de reunir ventilações (NBR 8160, 4.3.16).
                    // Reservar espaço para as junções na mesma coluna e usar chegada a 45°.
                    double subida = (comprimento - perna) * 0.01 + perna;
                    double inicioZ = Math.Max(a.Z, topoAparelhosMm.Value + 150);
                    double fimZ = Math.Max(inicioZ + subida, coluna.BaseMm.Z + 2 * coluna.DnMm);
                    if (ultimaLigacao.TryGetValue(coluna.Id, out double anterior))
                        fimZ = Math.Max(fimZ, anterior + 3 * coluna.DnMm);
                    if (fimZ > coluna.TopoMm - 2 * coluna.DnMm) continue;
                    inicioZ = fimZ - subida;
                    var alto = new Ponto(a.X, a.Y, inicioZ);
                    var chegada = new Ponto(coluna.BaseMm.X, coluna.BaseMm.Y, fimZ);
                    var diagonal = new Ponto(chegada.X - (chegada.X - a.X) * perna / comprimento,
                        chegada.Y - (chegada.Y - a.Y) * perna / comprimento, fimZ - perna);
                    int primeiroNovo = trechos.Count;
                    void Adicionar(Ponto de, Ponto ate) => trechos.Add(new TrechoSanitario(
                        de, ate, espera.DnMm, espera.Uhc, TipoTrechoSanitario.Ventilacao, espera.PecaId));
                    if (alto.Z > a.Z + Medida.Epsilon) Adicionar(a, alto);
                    Adicionar(alto, diagonal);
                    Adicionar(diagonal, chegada);
                    if (InterferenciaSanitaria.TemChoque(trechos, primeiroNovo))
                    {
                        trechos.RemoveRange(primeiroNovo, trechos.Count - primeiroNovo);
                        continue;
                    }
                    ultimaLigacao[coluna.Id] = fimZ;
                    propostas++;
                    break;
                }
            }
            if (propostas > 0)
                pendencias.Add("Ligação proposta à coluna de ventilação do modelo (ID " + string.Join(", ", ultimaLigacao.Keys.OrderBy(i => i))
                    + "). Confirmar a borda de transbordamento real, a capacidade da coluna, as interferências e a continuidade até a cobertura.");
            if (propostas < esperas.Length)
                pendencias.Add($"{esperas.Length - propostas} espera(s) sem coluna de ventilação compatível identificada a até 6 m. Defina o destino no projeto.");
            return new AlternativaSanitaria(alternativa.Nome, trechos, pendencias);
        }
    }
}
