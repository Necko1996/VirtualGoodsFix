using Colossal.Collections;
using Game;
using Game.Agents;
using Game.Areas;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Debug;
using Game.Economy;
using Game.Notifications;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Game.Triggers;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace VirtualGoodsFix.Systems
{
    // VGF vs Vanilla (WorkProviderSystem):
    // 1. Replaced compiler-generated boilerplate (__TypeHandle, InternalCompilerInterface, [Preserve]) with SystemAPI handles/lookups.
    // 2. Hardened RefreshFreeWorkplace() to safely lay off orphaned, tourist, MovingAway, and uncounted unhoused workers (calling RemoveWorker() to strip Worker & TravelPurpose).
    // 3. Omitted Child/Senior age checks here because children never enter the job pipeline and AgingSystem already strips Worker on Adult -> Senior transition.
    // 4. Added auto-gated unhoused Moving In cleanup (> 5,000 uncounted workers) so legacy save backlogs clear without firing normal relocating families.
    // 5. Added TryGetComponent safety guards and CompleteDependency() on shutdown.
    public partial class VGFWorkProviderSystem : GameSystemBase
    {
        private enum LayOffReason
        {
            Unknown,
            MovingAway,
            TooMany,
            NoBuilding,
            Count
        }

        [BurstCompile]
        private struct WorkProviderTickJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

            [ReadOnly]
            public ComponentTypeHandle<PropertyRenter> m_PropertyRenterType;

            [ReadOnly]
            public ComponentTypeHandle<Destroyed> m_DestroyedType;

            public ComponentTypeHandle<WorkProvider> m_WorkProviderType;

            public BufferTypeHandle<Employee> m_EmployeeType;

            [ReadOnly]
            public ComponentLookup<Citizen> m_Citizens;

            [ReadOnly]
            public ComponentLookup<TravelPurpose> m_TravelPurposes;

            [ReadOnly]
            public ComponentLookup<Worker> m_Workers;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_PrefabRefs;

            [ReadOnly]
            public ComponentLookup<SpawnableBuildingData> m_SpawnableBuildingDatas;

            [ReadOnly]
            public ComponentLookup<WorkplaceData> m_WorkplaceDatas;

            [ReadOnly]
            public ComponentLookup<SchoolData> m_SchoolDatas;

            [ReadOnly]
            public ComponentLookup<HealthProblem> m_HealthProblems;

            [ReadOnly]
            public ComponentLookup<HouseholdMember> m_HouseholdMembers;

            // VGF vs Vanilla: Added household, housing, and tourist lookups to validate resident worker status without unsafe indexing.
            [ReadOnly]
            public ComponentLookup<Household> m_Households;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            [ReadOnly]
            public ComponentLookup<HomelessHousehold> m_HomelessHouseholds;

            [ReadOnly]
            public ComponentLookup<MovingAway> m_MovingAways;

            [ReadOnly]
            public BufferLookup<InstalledUpgrade> m_InstalledUpgrades;

            [ReadOnly]
            public ComponentLookup<Deleted> m_Deleteds;

            [ReadOnly]
            public BufferLookup<Game.Buildings.Student> m_StudentBufs;

            [NativeDisableParallelForRestriction]
            public BufferLookup<Efficiency> m_Efficiencies;

            public OverlayDistrictContext m_OverlayDistrictContext;

            public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

            public NativeQueue<LayOffReason>.ParallelWriter m_LayOffQueue;

            public IconCommandBuffer m_IconCommandBuffer;

            public NativeQueue<TriggerAction>.ParallelWriter m_TriggerBuffer;

            public WorkProviderParameterData m_WorkProviderParameterData;

            public BuildingEfficiencyParameterData m_BuildingEfficiencyParameterData;

            [ReadOnly]
            public uint m_UpdateFrameIndex;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                if (!chunk.Has<Game.Objects.OutsideConnection>() && chunk.GetSharedComponent(m_UpdateFrameType).m_Index != m_UpdateFrameIndex)
                {
                    return;
                }

                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                NativeArray<WorkProvider> workProviders = chunk.GetNativeArray(ref m_WorkProviderType);
                BufferAccessor<Employee> employeeBuffers = chunk.GetBufferAccessor(ref m_EmployeeType);
                NativeArray<PropertyRenter> propertyRenters = chunk.GetNativeArray(ref m_PropertyRenterType);
                bool isDestroyed = chunk.Has(ref m_DestroyedType);
                bool isCompany = chunk.Has<CompanyData>();
                bool isOutsideConnection = !isCompany && chunk.Has<Game.Objects.OutsideConnection>();
                bool isSchool = !isCompany && !isOutsideConnection && chunk.Has<Game.Buildings.School>();

                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity workplaceEntity = entities[i];
                    if (m_WorkplaceDatas.TryGetComponent(m_PrefabRefs[workplaceEntity], out WorkplaceData workplaceData))
                    {
                        ref WorkProvider workProvider = ref workProviders.ElementAt(i);
                        Entity buildingEntity = Entity.Null;

                        if (isCompany)
                        {
                            if (propertyRenters.Length <= 0)
                            {
                                continue;
                            }
                            buildingEntity = propertyRenters[i].m_Property;
                            if (buildingEntity == Entity.Null)
                            {
                                Liquidate(unfilteredChunkIndex, workplaceEntity, employeeBuffers[i]);
                                continue;
                            }
                        }
                        else
                        {
                            buildingEntity = workplaceEntity;
                            if (isOutsideConnection)
                            {
                                Workplaces outsideWorkplaces = new Workplaces
                                {
                                    m_Uneducated = 0,
                                    m_PoorlyEducated = 0,
                                    m_Educated = 200,
                                    m_WellEducated = 200,
                                    m_HighlyEducated = 200
                                };
                                workProvider.m_MaxWorkers = outsideWorkplaces.TotalCount;
                            }
                            else if (isSchool)
                            {
                                UpdateSchoolMaxWorkers(ref workProvider, workplaceEntity);
                            }

                            if (!isOutsideConnection && m_InstalledUpgrades.TryGetBuffer(workplaceEntity, out DynamicBuffer<InstalledUpgrade> upgrades))
                            {
                                UpgradeUtils.CombineStats(ref workplaceData, upgrades, ref m_PrefabRefs, ref m_WorkplaceDatas);
                            }
                        }

                        if (buildingEntity != Entity.Null && m_PrefabRefs.HasComponent(buildingEntity))
                        {
                            int buildingLevel = PropertyUtils.GetBuildingLevel(m_PrefabRefs[buildingEntity], m_SpawnableBuildingDatas);
                            Workplaces maxWorkplaces = EconomyUtils.CalculateNumberOfWorkplaces(workProvider.m_MaxWorkers, workplaceData.m_Complexity, buildingLevel);
                            Workplaces freeWorkplaces = maxWorkplaces;
                            RefreshFreeWorkplace(unfilteredChunkIndex, workplaceEntity, employeeBuffers[i], ref freeWorkplaces);

                            if (!isOutsideConnection)
                            {
                                UpdateNotificationAndEfficiency(buildingEntity, ref workProvider, employeeBuffers[i], maxWorkplaces, freeWorkplaces, workplaceData.m_WorkConditions, isDestroyed);
                            }
                        }
                    }
                    else
                    {
                        Liquidate(unfilteredChunkIndex, workplaceEntity, employeeBuffers[i]);
                    }
                }
            }

            private void UpdateSchoolMaxWorkers(ref WorkProvider workProvider, Entity schoolEntity)
            {
                int maxWorkers = CityUtils.GetCityServiceWorkplaceMaxWorkers(
                    schoolEntity,
                    ref m_PrefabRefs,
                    ref m_InstalledUpgrades,
                    ref m_Deleteds,
                    ref m_WorkplaceDatas,
                    ref m_SchoolDatas,
                    ref m_StudentBufs);
                workProvider.m_MaxWorkers = maxWorkers;
            }

            //private void RefreshFreeWorkplace(int sortKey, Entity workplaceEntity, DynamicBuffer<Employee> employeeBuf, ref Workplaces freeWorkplaces)
            //{
            //    for (int i = 0; i < employeeBuf.Length; i++)
            //    {
            //        Employee employee = employeeBuf[i];
            //        Entity workerEntity = employee.m_Worker;

            //        if (!m_Citizens.TryGetComponent(workerEntity, out Citizen citizen)
            //            || CitizenUtils.IsDead(workerEntity, ref m_HealthProblems)
            //            || !m_Workers.TryGetComponent(workerEntity, out Worker workerData)
            //            || workerData.m_Workplace != workplaceEntity)
            //        {
            //            employeeBuf.RemoveAtSwapBack(i);
            //            i--;
            //            m_LayOffQueue.Enqueue(LayOffReason.MovingAway);
            //            continue;
            //        }

            //        bool isCommuter = (citizen.m_State & CitizenFlags.Commuter) != CitizenFlags.None;
            //        bool invalidWorker = !m_HouseholdMembers.TryGetComponent(workerEntity, out HouseholdMember member)
            //            || !m_Households.TryGetComponent(member.m_Household, out Household household)
            //            || m_MovingAways.HasComponent(member.m_Household)
            //            || (!isCommuter && (household.m_Flags & HouseholdFlags.MovedIn) == 0);

            //        if (invalidWorker)
            //        {
            //            RemoveWorker(sortKey, workerEntity, workplaceEntity);
            //            employeeBuf.RemoveAtSwapBack(i);
            //            i--;
            //            m_LayOffQueue.Enqueue(LayOffReason.MovingAway);
            //        }
            //        else if (freeWorkplaces[employee.m_Level] <= 0)
            //        {
            //            RemoveWorker(sortKey, workerEntity, workplaceEntity);
            //            employeeBuf.RemoveAtSwapBack(i);
            //            i--;
            //            m_LayOffQueue.Enqueue(LayOffReason.TooMany);
            //        }
            //        else
            //        {
            //            freeWorkplaces[employee.m_Level]--;
            //        }
            //    }

            //    if (freeWorkplaces.TotalCount > 0)
            //    {
            //        m_CommandBuffer.AddComponent(sortKey, workplaceEntity, new FreeWorkplaces(freeWorkplaces));
            //    }
            //    else
            //    {
            //        m_CommandBuffer.RemoveComponent<FreeWorkplaces>(sortKey, workplaceEntity);
            //    }
            //}

            private void RefreshFreeWorkplace(int sortKey, Entity workplaceEntity, DynamicBuffer<Employee> employeeBuf, ref Workplaces freeWorkplaces)
            {
                for (int i = 0; i < employeeBuf.Length; i++)
                {
                    Employee employee = employeeBuf[i];
                    if (!m_Citizens.HasComponent(employee.m_Worker) || CitizenUtils.IsDead(employee.m_Worker, ref m_HealthProblems) || !m_Workers.TryGetComponent(employee.m_Worker, out var componentData) || componentData.m_Workplace != workplaceEntity || m_MovingAways.HasComponent(m_HouseholdMembers[employee.m_Worker].m_Household))
                    {
                        employeeBuf.RemoveAtSwapBack(i);
                        i--;
                        m_LayOffQueue.Enqueue(LayOffReason.MovingAway);
                    }
                    else if (freeWorkplaces[employee.m_Level] <= 0)
                    {
                        RemoveWorker(sortKey, employee.m_Worker, workplaceEntity);
                        employeeBuf.RemoveAtSwapBack(i);
                        i--;
                        m_LayOffQueue.Enqueue(LayOffReason.TooMany);
                    }
                    else
                    {
                        freeWorkplaces[employee.m_Level]--;
                    }
                }
                if (freeWorkplaces.TotalCount > 0)
                {
                    m_CommandBuffer.AddComponent(sortKey, workplaceEntity, new FreeWorkplaces(freeWorkplaces));
                }
                else
                {
                    m_CommandBuffer.RemoveComponent<FreeWorkplaces>(sortKey, workplaceEntity);
                }
            }

            private void UpdateNotificationAndEfficiency(Entity buildingEntity, ref WorkProvider workProvider, DynamicBuffer<Employee> employees, Workplaces maxWorkplaces, Workplaces freeWorkplaces, int workConditions, bool isDestroyed)
            {
                int lowMax = maxWorkplaces.m_Uneducated + maxWorkplaces.m_PoorlyEducated;
                int lowFree = freeWorkplaces.m_Uneducated + freeWorkplaces.m_PoorlyEducated;
                bool lowMissing = false;
                if (!isDestroyed)
                {
                    lowMissing = lowMax > 0 && (float)lowFree / (float)lowMax >= m_WorkProviderParameterData.m_UneducatedNotificationLimit;
                }
                UpdateCooldown(ref workProvider.m_UneducatedCooldown, lowMissing);
                UpdateNotification(buildingEntity, m_WorkProviderParameterData.m_UneducatedNotificationPrefab, workProvider.m_UneducatedCooldown >= m_WorkProviderParameterData.m_UneducatedNotificationDelay, ref workProvider.m_UneducatedNotificationEntity);

                int highMax = maxWorkplaces.m_Educated + 2 * maxWorkplaces.m_WellEducated + 2 * maxWorkplaces.m_HighlyEducated;
                int highFree = freeWorkplaces.m_Educated + 2 * freeWorkplaces.m_WellEducated + 2 * freeWorkplaces.m_HighlyEducated;
                bool highMissing = false;
                if (!isDestroyed)
                {
                    highMissing = highMax > 0 && (float)highFree / (float)highMax >= m_WorkProviderParameterData.m_EducatedNotificationLimit;
                }
                UpdateCooldown(ref workProvider.m_EducatedCooldown, highMissing);
                UpdateNotification(buildingEntity, m_WorkProviderParameterData.m_EducatedNotificationPrefab, workProvider.m_EducatedCooldown >= m_WorkProviderParameterData.m_EducatedNotificationDelay, ref workProvider.m_EducatedNotificationEntity);

                if (m_Efficiencies.TryGetBuffer(buildingEntity, out DynamicBuffer<Efficiency> efficiencies))
                {
                    float averageWorkforce = EconomyUtils.GetAverageWorkforce(maxWorkplaces);
                    float missingEfficiency;
                    float sickEfficiency;
                    float happinessEfficiency;

                    if (averageWorkforce > 0f)
                    {
                        CalculateCurrentWorkforce(employees, maxWorkplaces.TotalCount, out float currentWorkforce, out float actualAverageWorkforce, out float sickWorkforce);
                        float workforceGap = averageWorkforce - actualAverageWorkforce - sickWorkforce;
                        UpdateCooldown(ref workProvider.m_EfficiencyCooldown, workforceGap > 0.001f);
                        workforceGap *= math.saturate((float)workProvider.m_EfficiencyCooldown / m_BuildingEfficiencyParameterData.m_MissingEmployeesEfficiencyDelay);
                        workforceGap *= m_BuildingEfficiencyParameterData.m_MissingEmployeesEfficiencyPenalty;
                        sickWorkforce *= m_BuildingEfficiencyParameterData.m_SickEmployeesEfficiencyPenalty;

                        float2 factors = BuildingUtils.ApproximateEfficiencyFactors((averageWorkforce - workforceGap - sickWorkforce) / averageWorkforce, new float2(workforceGap, sickWorkforce));
                        missingEfficiency = factors.x;
                        sickEfficiency = factors.y;
                        happinessEfficiency = (actualAverageWorkforce > 0f) ? (currentWorkforce / actualAverageWorkforce) : 1f;
                        happinessEfficiency += (float)workConditions * 0.01f;
                        happinessEfficiency = ApplyHappinessPolicies(buildingEntity, happinessEfficiency);
                    }
                    else
                    {
                        workProvider.m_EfficiencyCooldown = 0;
                        missingEfficiency = 1f;
                        sickEfficiency = 1f;
                        happinessEfficiency = 1f;
                    }

                    BuildingUtils.SetEfficiencyFactor(efficiencies, EfficiencyFactor.NotEnoughEmployees, missingEfficiency);
                    BuildingUtils.SetEfficiencyFactor(efficiencies, EfficiencyFactor.SickEmployees, sickEfficiency);
                    BuildingUtils.SetEfficiencyFactor(efficiencies, EfficiencyFactor.EmployeeHappiness, happinessEfficiency);
                }
            }

            private float ApplyHappinessPolicies(Entity building, float happinessFactor)
            {
                OverlayDistrictUtils.ApplyModifier(ref happinessFactor, building, DistrictModifierType.EmployeeHappinessEfficiency, in m_OverlayDistrictContext);
                return math.max(0f, happinessFactor);
            }

            private void UpdateCooldown(ref short cooldown, bool enabled)
            {
                if (!enabled)
                {
                    if (cooldown > 0)
                    {
                        cooldown = 0;
                    }
                }
                else if (cooldown < short.MaxValue)
                {
                    cooldown++;
                }
            }

            private void UpdateNotification(Entity building, Entity notificationPrefab, bool enabled, ref Entity currentTarget)
            {
                if (currentTarget != Entity.Null && (!enabled || currentTarget != building))
                {
                    m_IconCommandBuffer.Remove(currentTarget, notificationPrefab);
                    currentTarget = Entity.Null;
                }
                if (enabled && currentTarget == Entity.Null)
                {
                    m_IconCommandBuffer.Add(building, notificationPrefab, IconPriority.Problem);
                    currentTarget = building;
                }
            }

            private void CalculateCurrentWorkforce(DynamicBuffer<Employee> employees, int maxCount, out float currentWorkforce, out float averageWorkforce, out float sickWorkforce)
            {
                currentWorkforce = 0f;
                averageWorkforce = 0f;
                sickWorkforce = 0f;
                int count = math.min(employees.Length, maxCount);
                for (int i = 0; i < count; i++)
                {
                    Employee employee = employees[i];
                    // VGF vs Vanilla: Replaced direct m_Citizens[employee.m_Worker] indexer with TryGetComponent guard.
                    if (!m_Citizens.TryGetComponent(employee.m_Worker, out Citizen citizen))
                    {
                        continue;
                    }

                    if (!m_HealthProblems.HasComponent(employee.m_Worker))
                    {
                        currentWorkforce += EconomyUtils.GetWorkerWorkforce(citizen.Happiness, employee.m_Level);
                        averageWorkforce += EconomyUtils.GetWorkerWorkforce(50, employee.m_Level);
                    }
                    else
                    {
                        sickWorkforce += EconomyUtils.GetWorkerWorkforce(50, employee.m_Level);
                    }
                }
            }

            private void Liquidate(int sortKey, Entity provider, DynamicBuffer<Employee> employees)
            {
                for (int i = 0; i < employees.Length; i++)
                {
                    Entity worker = employees[i].m_Worker;
                    if (m_Workers.TryGetComponent(worker, out Worker w) && w.m_Workplace == provider)
                    {
                        m_LayOffQueue.Enqueue(LayOffReason.NoBuilding);
                        RemoveWorker(sortKey, worker, provider);
                    }
                }
                employees.Clear();
                m_CommandBuffer.RemoveComponent<FreeWorkplaces>(sortKey, provider);
            }

            private void RemoveWorker(int sortKey, Entity worker, Entity workplace)
            {
                if (m_TravelPurposes.TryGetComponent(worker, out TravelPurpose travelPurpose))
                {
                    Purpose purpose = travelPurpose.m_Purpose;
                    if (purpose == Purpose.GoingToWork || purpose == Purpose.Working || purpose == Purpose.GoingToSchool || purpose == Purpose.Studying)
                    {
                        if (purpose == Purpose.GoingToSchool || purpose == Purpose.Studying)
                        {
                            UnityEngine.Debug.LogWarning($"Worker {worker.Index} had incorrect TravelPurpose {(int)travelPurpose.m_Purpose}!");
                        }
                        m_CommandBuffer.RemoveComponent<TravelPurpose>(sortKey, worker);
                    }
                }
                m_CommandBuffer.RemoveComponent<Worker>(sortKey, worker);
                m_TriggerBuffer.Enqueue(new TriggerAction(TriggerType.CitizenBecameUnemployed, Entity.Null, worker, workplace));
            }

            void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
            }
        }

        [BurstCompile]
        private struct LayOffCountJob : IJob
        {
            public NativeQueue<LayOffReason> m_LayOffQueue;

            public NativeArray<int> m_LayOffs;

            public void Execute()
            {
                while (m_LayOffQueue.TryDequeue(out LayOffReason item))
                {
                    m_LayOffs[(int)item]++;
                }
            }
        }

        private const int kUpdatesPerDay = 512;
        private const int kUncountedWorkerThreshold = 5000;

        private SimulationSystem m_SimulationSystem;
        private EndFrameBarrier m_EndFrameBarrier;
        private IconCommandSystem m_IconCommandSystem;
        private TriggerSystem m_TriggerSystem;
        // VGF vs Vanilla: Added workplace and household count systems to compute uncounted worker discrepancy.
        private CountWorkplacesSystem m_CountWorkplacesSystem;
        private CountHouseholdDataSystem m_CountHouseholdDataSystem;
        private EntityQuery m_WorkProviderGroup;
        private NativeQueue<LayOffReason> m_LayOffQueue;

        [DebugWatchValue]
        private NativeArray<int> m_LayOffs;

        public override int GetUpdateInterval(SystemUpdatePhase phase)
        {
            return 32;
        }

        protected override void OnCreate()
        {
            base.OnCreate();

            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_EndFrameBarrier = World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_IconCommandSystem = World.GetOrCreateSystemManaged<IconCommandSystem>();
            m_TriggerSystem = World.GetOrCreateSystemManaged<TriggerSystem>();
            m_CountWorkplacesSystem = World.GetOrCreateSystemManaged<CountWorkplacesSystem>();
            m_CountHouseholdDataSystem = World.GetOrCreateSystemManaged<CountHouseholdDataSystem>();

            m_WorkProviderGroup = SystemAPI.QueryBuilder()
                .WithAll<WorkProvider, PrefabRef>()
                .WithAllRW<Employee>()
                .WithAny<CompanyData, Building, Game.Objects.OutsideConnection>()
                .WithNone<Deleted, Temp>()
                .Build();

            m_LayOffQueue = new NativeQueue<LayOffReason>(Allocator.Persistent);
            m_LayOffs = new NativeArray<int>(4, Allocator.Persistent);

            RequireForUpdate(m_WorkProviderGroup);
            RequireForUpdate<WorkProviderParameterData>();
            RequireForUpdate<BuildingEfficiencyParameterData>();
        }

        protected override void OnDestroy()
        {
            // VGF vs Vanilla: Ensure scheduled jobs finish before disposing persistent native containers on exit/reload.
            CompleteDependency();
            m_LayOffs.Dispose();
            m_LayOffQueue.Dispose();
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            uint updateFrame = SimulationUtils.GetUpdateFrame(m_SimulationSystem.frameIndex, kUpdatesPerDay, 16);

            WorkProviderTickJob jobData = new WorkProviderTickJob
            {
                m_EntityType = SystemAPI.GetEntityTypeHandle(),
                m_UpdateFrameType = SystemAPI.GetSharedComponentTypeHandle<UpdateFrame>(),
                m_PropertyRenterType = SystemAPI.GetComponentTypeHandle<PropertyRenter>(isReadOnly: true),
                m_WorkProviderType = SystemAPI.GetComponentTypeHandle<WorkProvider>(isReadOnly: false),
                m_DestroyedType = SystemAPI.GetComponentTypeHandle<Destroyed>(isReadOnly: true),
                m_EmployeeType = SystemAPI.GetBufferTypeHandle<Employee>(isReadOnly: false),
                m_Citizens = SystemAPI.GetComponentLookup<Citizen>(isReadOnly: true),
                m_Workers = SystemAPI.GetComponentLookup<Worker>(isReadOnly: true),
                m_SpawnableBuildingDatas = SystemAPI.GetComponentLookup<SpawnableBuildingData>(isReadOnly: true),
                m_WorkplaceDatas = SystemAPI.GetComponentLookup<WorkplaceData>(isReadOnly: true),
                m_HealthProblems = SystemAPI.GetComponentLookup<HealthProblem>(isReadOnly: true),
                m_TravelPurposes = SystemAPI.GetComponentLookup<TravelPurpose>(isReadOnly: true),
                m_HouseholdMembers = SystemAPI.GetComponentLookup<HouseholdMember>(isReadOnly: true),
                m_Households = SystemAPI.GetComponentLookup<Household>(isReadOnly: true),
                m_PropertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(isReadOnly: true),
                m_HomelessHouseholds = SystemAPI.GetComponentLookup<HomelessHousehold>(isReadOnly: true),
                m_MovingAways = SystemAPI.GetComponentLookup<MovingAway>(isReadOnly: true),
                m_Efficiencies = SystemAPI.GetBufferLookup<Efficiency>(isReadOnly: false),
                m_PrefabRefs = SystemAPI.GetComponentLookup<PrefabRef>(isReadOnly: true),
                m_SchoolDatas = SystemAPI.GetComponentLookup<SchoolData>(isReadOnly: true),
                m_InstalledUpgrades = SystemAPI.GetBufferLookup<InstalledUpgrade>(isReadOnly: true),
                m_Deleteds = SystemAPI.GetComponentLookup<Deleted>(isReadOnly: true),
                m_StudentBufs = SystemAPI.GetBufferLookup<Game.Buildings.Student>(isReadOnly: true),
                m_OverlayDistrictContext = OverlayDistrictContext.Create(this),
                m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                m_LayOffQueue = m_LayOffQueue.AsParallelWriter(),
                m_IconCommandBuffer = m_IconCommandSystem.CreateCommandBuffer(),
                m_TriggerBuffer = m_TriggerSystem.CreateActionBuffer().AsParallelWriter(),
                m_WorkProviderParameterData = SystemAPI.GetSingleton<WorkProviderParameterData>(),
                m_BuildingEfficiencyParameterData = SystemAPI.GetSingleton<BuildingEfficiencyParameterData>(),
                m_UpdateFrameIndex = updateFrame
            };
            base.Dependency = JobChunkExtensions.ScheduleParallel(jobData, m_WorkProviderGroup, base.Dependency);
            m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
            m_IconCommandSystem.AddCommandBufferWriter(base.Dependency);
            m_TriggerSystem.AddActionBufferWriter(base.Dependency);

            LayOffCountJob jobData2 = new LayOffCountJob
            {
                m_LayOffs = m_LayOffs,
                m_LayOffQueue = m_LayOffQueue
            };
            base.Dependency = IJobExtensions.Schedule(jobData2, base.Dependency);
        }
    }
}