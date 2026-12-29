using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>As alturas de um pavimento: as da leitura e as que o usuário informa.</summary>
    internal sealed class AlturasDaJanela : StackPanel
    {
        private readonly string _pavimento;
        private readonly TextBlock _semLeitura = BlocoDeTexto.Normal("Alturas ainda não lidas"), _avisos = BlocoDeTexto.Alerta();
        private readonly Grid _lidas = new Grid();
        private readonly TextBlock _entreforro, _peDireitoLido, _sobViga, _ateALajeLida;
        private readonly CampoDeNumero _peDireito, _ateALaje;
        private readonly CheckBox _peDireitoEmTodo, _lajeEmTodo;
        private AlturasDoPavimento _alturas;

        internal AlturasDaJanela(string pavimento, Action aoMudar)
        {
            _pavimento = pavimento;
            _lidas.ColumnDefinitions.Add(new ColumnDefinition { Width = LinhaDeCampo.LarguraDoRotulo });
            _lidas.ColumnDefinitions.Add(new ColumnDefinition());
            _entreforro = Lida("Entreforro");
            _peDireitoLido = Lida("Pé-direito");
            _sobViga = Lida("Altura sob viga");
            _ateALajeLida = Lida("Altura livre até a laje");
            foreach (UIElement bloco in new UIElement[] { BlocoDeTexto.Nota("No " + pavimento), _semLeitura, _lidas, _avisos })
                Children.Add(bloco);
            (_peDireito, _peDireitoEmTodo) = Informada("Pé-direito", aoMudar);
            (_ateALaje, _lajeEmTodo) = Informada("Altura até a laje", aoMudar);
            Mostrar(null);
        }

        internal IReadOnlyList<CampoDeNumero> Campos => new[] { _peDireito, _ateALaje };

        internal void Limpar()
        {
            _peDireito.Limpar();
            _ateALaje.Limpar();
            _peDireitoEmTodo.IsChecked = _lajeEmTodo.IsChecked = false;
        }

        internal Action Guardar()
        {
            bool? peDireitoEmTodo = _peDireitoEmTodo.IsChecked, lajeEmTodo = _lajeEmTodo.IsChecked;
            return _peDireito.Guardar() + _ateALaje.Guardar() + (() =>
            {
                _peDireitoEmTodo.IsChecked = peDireitoEmTodo;
                _lajeEmTodo.IsChecked = lajeEmTodo;
            });
        }

        /// <summary>O que o usuário digitou. Exige os campos válidos.</summary>
        internal AlturasInformadas Informadas => new AlturasInformadas(_peDireito.Valor, _ateALaje.Valor,
            _peDireitoEmTodo.IsChecked == true, _lajeEmTodo.IsChecked == true);

        /// <summary>O que a leitura mostrou que falta e o campo ainda não diz. Nulo quando nada falta ou nada foi lido.</summary>
        internal string Falta
        {
            get
            {
                if (_alturas == null) return null;
                if (_alturas.FaltaAlturaAteALaje && _ateALaje.Valor == null) return $"Informe a altura até a laje do {_pavimento}.";
                return _alturas.FaltaPeDireito && _peDireito.Valor == null ? $"Informe o pé-direito do {_pavimento}." : null;
            }
        }

        /// <param name="alturas">Nulas sem leitura.</param>
        internal void Mostrar(AlturasDoPavimento alturas)
        {
            _alturas = alturas;
            _semLeitura.Visibility = alturas == null ? Visibility.Visible : Visibility.Collapsed;
            _lidas.Visibility = alturas == null ? Visibility.Collapsed : Visibility.Visible;
            _entreforro.Text = TextoDeShafts.DaFaixa(alturas?.Entreforro);
            _peDireitoLido.Text = TextoDeShafts.DaFaixa(alturas?.PeDireito);
            _sobViga.Text = TextoDeShafts.DaFaixa(alturas?.AlturaSobViga);
            _ateALajeLida.Text = TextoDeShafts.DaFaixa(alturas?.AlturaLivreAteALaje);
            BlocoDeTexto.Trocar(_avisos, alturas == null ? null : string.Join("\n", alturas.Avisos));
        }

        private TextBlock Lida(string altura)
        {
            TextBlock valor = BlocoDeTexto.Normal();
            Grid.SetColumn(valor, 1);
            foreach (TextBlock texto in new[] { BlocoDeTexto.Normal(altura), valor })
            {
                Grid.SetRow(texto, _lidas.RowDefinitions.Count);
                _lidas.Children.Add(texto);
            }
            _lidas.RowDefinitions.Add(new RowDefinition());
            return valor;
        }

        private (CampoDeNumero, CheckBox) Informada(string altura, Action aoMudar)
        {
            var emTodo = new CheckBox { Content = "Usar em todo o pavimento", FontSize = BlocoDeTexto.Pequeno };
            string nome = $"{altura} do {_pavimento}";
            AutomationProperties.SetName(emTodo, "Usar em todo o pavimento: " + nome);
            var campo = new CampoDeNumero(altura + " (m)", nome + " (m)", AlturasInformadas.TentarLerMetros,
                AlturasInformadas.OQueDigitar, emTodo, aoMudar);
            emTodo.Checked += (_, __) => aoMudar();
            emTodo.Unchecked += (_, __) => aoMudar();
            Children.Add(campo);
            return (campo, emTodo);
        }
    }
}
