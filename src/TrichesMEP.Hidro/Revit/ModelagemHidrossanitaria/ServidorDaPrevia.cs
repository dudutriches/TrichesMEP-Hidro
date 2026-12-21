using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;
using Autodesk.Revit.DB.ExternalService;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal abstract class ServidorDaPrevia : IDirectContext3DServer, IDisposable
    {
        // A sonda de desempenho do One Click consulta o serviço pelo nome deste campo.
        protected MultiServerService _servico;

        protected static double? CotaDoCorte(ViewPlan planta)
        {
            using (var faixa = planta.GetViewRange())
            {
                const PlanViewPlane plano = PlanViewPlane.CutPlane;
                if (planta.Document.GetElement(faixa.GetLevelId(plano)) is Level nivel)
                    return nivel.ProjectElevation + faixa.GetOffset(plano);
                return planta.GenLevel?.ProjectElevation;
            }
        }

        protected void Ativar(Document documento)
        {
            _servico = ExternalServiceRegistry.GetService(GetServiceId()) as MultiServerService
                ?? throw new InvalidOperationException("Prévia gráfica indisponível no Revit.");
            var ativos = _servico.GetActiveServerIds(documento).ToList();
            bool porDocumento = ativos.Count > 0;
            if (!porDocumento) ativos = _servico.GetActiveServerIds().ToList();
            try
            {
                _servico.AddServer(this);
                ativos.Add(GetServerId());
                if (porDocumento) _servico.SetActiveServers(ativos, documento);
                else _servico.SetActiveServers(ativos);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        protected void Desativar(Document documento, string comando, Action redesenhar)
        {
            var id = GetServerId();
            void Limpar(string etapa, Action acao)
            {
                try { acao(); }
                catch (Exception ex) { Log.Erro(comando + ": " + etapa, ex); }
            }
            // Retira apenas este servidor da lista atual para preservar outros add-ins.
            Limpar("falha ao desativar a prévia.", () =>
            {
                if (!documento.IsValidObject) return;
                var locais = _servico.GetActiveServerIds(documento).ToList();
                if (locais.Remove(id)) _servico.SetActiveServers(locais, documento);
            });
            Limpar("falha ao desativar a prévia global.", () =>
            {
                var ativos = _servico.GetActiveServerIds().ToList();
                if (ativos.Remove(id)) _servico.SetActiveServers(ativos);
            });
            Limpar("falha ao remover a prévia.", () =>
            {
                if (_servico.IsRegisteredServerId(id)) _servico.RemoveServer(id);
            });
            Limpar("falha ao atualizar a planta após a prévia.", () =>
            {
                if (documento.IsValidObject) redesenhar();
            });
        }

        public ExternalServiceId GetServiceId() => ExternalServices.BuiltInExternalServices.DirectContext3DService;
        public string GetVendorId() => "TRIC";
        public string GetApplicationId() => string.Empty;
        public string GetSourceId() => string.Empty;
        public bool UsesHandles() => false;
        public bool UseInTransparentPass(View vista) => true;

        public abstract Guid GetServerId();
        public abstract string GetName();
        public abstract string GetDescription();
        public abstract bool CanExecute(View vista);
        public abstract Outline GetBoundingBox(View vista);
        public abstract void RenderScene(View vista, DisplayStyle estilo);
        public abstract void Dispose();
    }
}
