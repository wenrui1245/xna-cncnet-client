#nullable enable
using System.Collections.Generic;
using System.Linq;

using ClientCore;
using ClientCore.Launch;

using ClientGUI;

using Rampastring.Tools;

namespace DTAClient.Domain
{
    public class DirectDrawWrapperManager
    {
        private const string RENDERERS_INI = "Renderers.ini";
        private readonly List<DirectDrawWrapper> renderers = new();

        public DirectDrawWrapper? SelectedRenderer { get; private set; }
        public bool UsesNativeRenderer => SelectedRenderer is null;

        public DirectDrawWrapperManager()
        {
            if (YrGraphicsSettings.IsNativeEngine(ClientConfiguration.Instance.GetGameExecutableName()))
            {
                // The x64 engine owns rendering and window management. Skip legacy launch overrides.
                GameProcessHost.UseQres = false;
                GameProcessHost.SingleCoreAffinity = false;

                return;
            }

            var renderersIni = new IniFile(SafePath.CombineFilePath(ProgramConstants.GetBaseResourcePath(), RENDERERS_INI));

            var keys = renderersIni.GetSectionKeys("Renderers");
            if (keys == null)
                throw new ClientConfigurationException("[Renderers] not found from Renderers.ini!");

            foreach (string key in keys)
            {
                string internalName = renderersIni.GetStringValue("Renderers", key, string.Empty);

                var ddWrapper = new DirectDrawWrapper(internalName, renderersIni);
                renderers.Add(ddWrapper);
            }

            OSVersion osVersion = ClientConfiguration.Instance.GetOperatingSystemVersion();

            string defaultRenderer = renderersIni.GetStringValue("DefaultRenderer", osVersion.ToString(), string.Empty);

            if (string.IsNullOrEmpty(defaultRenderer))
                throw new ClientConfigurationException("Invalid or missing default renderer for operating system: " + osVersion);

            string renderer = UserINISettings.Instance.Renderer;

            SelectedRenderer = renderers.Find(r => r.InternalName == renderer)
                ?? renderers.Find(r => r.InternalName == defaultRenderer)
                ?? throw new ClientConfigurationException("Missing renderer: " + renderer);

            GameProcessHost.UseQres = SelectedRenderer.UseQres;
            GameProcessHost.SingleCoreAffinity = SelectedRenderer.SingleCoreAffinity;
        }

        public IEnumerable<DirectDrawWrapper> GetRenderers(OSVersion localOS)
            => renderers.Where(r => r.IsCompatibleWithOS(localOS) && !r.Hidden);

        public void Save(DirectDrawWrapper? newSelectedRenderer)
        {
            var originalRenderer = SelectedRenderer;
            if (originalRenderer is null)
                return;

            var selectedRenderer = newSelectedRenderer ?? originalRenderer;

            if (selectedRenderer != originalRenderer ||
                !SafePath.GetFile(ProgramConstants.GamePath, selectedRenderer.ConfigFileName).Exists)
            {
                foreach (var renderer in renderers.Where(renderer => renderer != selectedRenderer))
                {
                    renderer.Clean();
                }
            }

            selectedRenderer.Apply();
            SelectedRenderer = selectedRenderer;

            GameProcessHost.UseQres = selectedRenderer.UseQres;
            GameProcessHost.SingleCoreAffinity = selectedRenderer.SingleCoreAffinity;

            UserINISettings.Instance.Renderer.Value = selectedRenderer.InternalName;
        }
    }
}
