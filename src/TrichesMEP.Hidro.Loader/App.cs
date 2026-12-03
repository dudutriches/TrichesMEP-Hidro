using System;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>
    /// Aplicação registrada no TrichesMEP.Hidro.addin. Cria a aba com o faixa.json da versão ativa; se a versão não
    /// puder ser lida (current.txt ausente, pasta inexistente, faixa.json inválido), cria a aba com a definição
    /// embutida no loader, e cada clique mostra o erro da versão.
    /// </summary>
    public sealed class App : IExternalApplication
    {
        private const string Encerramento = "TrichesMEP.Hidro.Mangueiras.Encerrar";
        private static Assembly _versaoDoServico;
        private ImagensFaixa _imagensFaixa;
        /// <summary>Definição usada na criação da aba; null antes do OnStartup.</summary>
        public static FaixaDef Definicao { get; private set; }

        /// <summary>Comando (tipo na versão) do botão ou item de lista com este Id, segundo o faixa.json lido na inicialização.</summary>
        public static string Comando(string id)
        {
            return (Definicao ?? FaixaDef.Padrao()).ComandoDe(id);
        }

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                string pastaIcones;
                Exception erro;
                var def = FaixaDef.DaVersao(Encaminhador.Versao, out pastaIcones, out erro);
                if (erro != null)
                    RegistroLoader.Erro("Aba criada com a definição embutida no loader.", erro);
                Definicao = def;
                Faixa.Criar(application, def, pastaIcones);
                EspacamentoFaixa.Aplicar(def);
                _imagensFaixa = new ImagensFaixa(Autodesk.Windows.ComponentManager.Ribbon, def);
                RegistroLoader.Info("Aba " + def.Aba + " criada com " + def.Botoes.Count + " botões e " + def.Comandos().Count() + " comandos; ícones de "
                    + (pastaIcones ?? "(nenhuma pasta)") + ".");
            }
            catch (Exception ex)
            {
                RegistroLoader.Erro("Falha ao criar a aba TrichesMEP Hidro.", ex);
            }
            try { SincronizarServico(Encaminhador.Versao.Carregar(), application.ActiveAddInId); }
            catch (Exception ex) { RegistroLoader.Erro("Falha ao carregar a versão para inicializar a medição das mangueiras.", ex); }
            return Result.Succeeded;
        }

        internal static void SincronizarServico(Assembly versao, AddInId dono)
        {
            if (ReferenceEquals(versao, _versaoDoServico)) return;
            try
            {
                var servico = versao.GetType("TrichesMEP.Hidro.Revit.FerramentasMep.ServicoMangueiras", false);
                var iniciar = servico?.GetMethod("Iniciar", new[] { typeof(AddInId) });
                if (iniciar == null) EncerrarServico();
                else iniciar.Invoke(null, new object[] { dono });
                _versaoDoServico = versao;
            }
            catch (Exception ex) { RegistroLoader.Erro("Falha ao ativar a medição das mangueiras na versão selecionada.", ex); }
        }

        private static void EncerrarServico()
        {
            var encerrar = AppDomain.CurrentDomain.GetData(Encerramento) as Action;
            encerrar?.Invoke();
            _versaoDoServico = null;
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            try { EncerrarServico(); }
            catch (Exception ex) { RegistroLoader.Erro("Falha ao encerrar a medição das mangueiras.", ex); }
            _imagensFaixa?.Dispose();
            _imagensFaixa = null;
            return Result.Succeeded;
        }
    }
}
