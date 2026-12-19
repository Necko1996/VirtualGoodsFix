using System.Reflection;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Game.Serialization;
using Game.Settings;
using Game.Simulation;
using Unity.Entities;
using VirtualGoodsFix.Systems;

namespace VirtualGoodsFix
{
    public class Mod : IMod
    {
        public static string Name => Assembly.GetExecutingAssembly().GetName().Name;
        public static string Version => Assembly.GetExecutingAssembly().GetName().Version.ToString(4);
        public static string InformationalVersion => Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;

        public static ILog log = LogManager.GetLogger($"{nameof(VirtualGoodsFix)}.{nameof(Mod)}").SetShowsErrorsInUI(false);
        public static Setting m_Setting { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info(nameof(OnLoad));

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
            {
                log.Info($"Current mod asset at {asset.path}");
            }

            log.Info(Name + ' ' + Version + ' ' + InformationalVersion);

            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<ResourceBuyerSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<HouseholdFindPropertySystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<UtilityFeeSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<StorageTransferSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<StorageCompanySystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<PostDeserialize<StorageCompanySystem>>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<ResourceExporterSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<FindJobSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<CitizenFindJobSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<WorkProviderSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<HouseholdSpawnSystem>().Enabled = false;

            updateSystem.UpdateAt<VGFResourceBuyerSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<VGFHouseholdFindPropertySystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<VGFUtilityFeeSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<VGFStorageTransferSystem>(SystemUpdatePhase.GameSimulation);

            updateSystem.UpdateBefore<VGFStorageCompanySystem, VGFStorageTransferSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<PostDeserialize<VGFStorageCompanySystem>>(SystemUpdatePhase.Deserialize);

            updateSystem.UpdateAt<VGFResourceExporterSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<VGFFindJobSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<VGFCitizenFindJobSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<VGFWorkProviderSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<VGFHouseholdSpawnSystem>(SystemUpdatePhase.GameSimulation);
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
        }
    }
}
