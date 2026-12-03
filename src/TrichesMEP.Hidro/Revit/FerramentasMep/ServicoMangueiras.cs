using System;
using Autodesk.Revit.DB;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Entrada do loader para esta revisão do atualizador da mangueira adaptativa.</summary>
    public static class ServicoMangueiras
    {
        private const string Encerramento = "TrichesMEP.Hidro.Mangueiras.Encerrar";
        private static AtualizadorMangueiras _atualizador;

        public static void Iniciar(AddInId dono)
        {
            if (_atualizador != null && UpdaterRegistry.IsUpdaterRegistered(_atualizador.GetUpdaterId())) return;
            var desligarAnterior = AppDomain.CurrentDomain.GetData(Encerramento) as Action;
            desligarAnterior?.Invoke();
            var atualizador = new AtualizadorMangueiras(dono);
            UpdaterRegistry.RegisterUpdater(atualizador, true);
            try
            {
                atualizador.RegistrarGatilhos();
                _atualizador = atualizador;
                AppDomain.CurrentDomain.SetData(Encerramento, (Action)Encerrar);
            }
            catch
            {
                UpdaterRegistry.UnregisterUpdater(atualizador.GetUpdaterId());
                throw;
            }
        }

        private static void Encerrar()
        {
            if (_atualizador != null && UpdaterRegistry.IsUpdaterRegistered(_atualizador.GetUpdaterId()))
                UpdaterRegistry.UnregisterUpdater(_atualizador.GetUpdaterId());
            _atualizador = null;
            AppDomain.CurrentDomain.SetData(Encerramento, null);
        }
    }
}
