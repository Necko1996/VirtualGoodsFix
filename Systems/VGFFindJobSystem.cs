using Colossal.Collections;
using Game;
using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.Common;
using Game.Companies;
using Game.Debug;
using Game.Pathfind;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Game.Triggers;
using Game.Vehicles;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace VirtualGoodsFix.Systems
{
    public partial class VGFFindJobSystem : GameSystemBase
    {
        [BurstCompile]
        private struct ClearFreeCacheJob : IJob
        {
            [WriteOnly]
            public NativeArray<int> m_FreeCache;

            public void Execute()
            {
                for (int i = 0; i < m_FreeCache.Length; i++)
                {
                    m_FreeCache[i] = 0;
                }
            }
        }

        [BurstCompile]
        private struct CalculateFreeWorkplaceJob : IJobChunk
        {
            [ReadOnly]
            public ComponentTypeHandle<FreeWorkplaces> m_FreeWorkplacesType;

            public NativeArray<int> m_FreeCache;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<FreeWorkplaces> nativeArray = chunk.GetNativeArray(ref m_FreeWorkplacesType);

                int uneducated = 0;
                int poorlyEducated = 0;
                int educated = 0;
                int wellEducated = 0;
                int highlyEducated = 0;

                for (int i = 0; i < nativeArray.Length; i++)
                {
                    FreeWorkplaces free = nativeArray[i];
                    uneducated += free.m_Uneducated;
                    poorlyEducated += free.m_PoorlyEducated;
                    educated += free.m_Educated;
                    wellEducated += free.m_WellEducated;
                    highlyEducated += free.m_HighlyEducated;
                }

                m_FreeCache[0] += uneducated;
                m_FreeCache[1] += poorlyEducated;
                m_FreeCache[2] += educated;
                m_FreeCache[3] += wellEducated;
                m_FreeCache[4] += highlyEducated;
            }
        }

        [BurstCompile]
        private struct FindJobJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public ComponentTypeHandle<Owner> m_OwnerType;

            [ReadOnly]
            public ComponentTypeHandle<JobSeeker> m_JobSeekerType;

            [ReadOnly]
            public ComponentTypeHandle<CurrentBuilding> m_CurrentBuildingType;

            [ReadOnly]
            public ComponentLookup<HouseholdMember> m_HouseholdMembers;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            [ReadOnly]
            public ComponentLookup<Citizen> m_CitizenDatas;

            [ReadOnly]
            public ComponentLookup<Worker> m_Workers;

            [ReadOnly]
            public ComponentLookup<Household> m_Households;

            [ReadOnly]
            public ComponentLookup<HomelessHousehold> m_HomelessHouseholds;

            [ReadOnly]
            public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

            [ReadOnly]
            public ComponentLookup<Deleted> m_Deleteds;

            [ReadOnly]
            public BufferLookup<HouseholdCitizen> m_HouseholdCitizens;

            [ReadOnly]
            public BufferLookup<OwnedVehicle> m_OwnedVehicles;

            [ReadOnly]
            public ComponentLookup<Game.Vehicles.PersonalCar> m_PersonalCars;

            public NativeQueue<SetupQueueItem>.ParallelWriter m_PathfindQueue;

            public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

            [ReadOnly]
            public NativeArray<int> m_FreeCache;

            [ReadOnly]
            public NativeArray<int> m_EmployableByEducation;

            public RandomSeed m_RandomSeed;

            [ReadOnly]
            public TripPriorityParametersData m_TripPriorityParameters;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> nativeArray = chunk.GetNativeArray(m_EntityType);
                NativeArray<Owner> nativeArray2 = chunk.GetNativeArray(ref m_OwnerType);
                NativeArray<JobSeeker> nativeArray3 = chunk.GetNativeArray(ref m_JobSeekerType);
                NativeArray<CurrentBuilding> nativeArray4 = chunk.GetNativeArray(ref m_CurrentBuildingType);
                Random random = m_RandomSeed.GetRandom(unfilteredChunkIndex);
                bool hasCurrentBuilding = chunk.Has(ref m_CurrentBuildingType);

                for (int i = 0; i < nativeArray.Length; i++)
                {
                    Entity entity2 = nativeArray[i];
                    Entity owner = nativeArray2[i].m_Owner;
                    if (m_Deleteds.HasComponent(owner) || !m_CitizenDatas.HasComponent(owner))
                    {
                        m_CommandBuffer.AddComponent(unfilteredChunkIndex, entity2, default(Deleted));
                        continue;
                    }

                    if (!m_HouseholdMembers.TryGetComponent(owner, out var householdMember))
                    {
                        m_CommandBuffer.SetComponentEnabled<HasJobSeeker>(unfilteredChunkIndex, owner, value: false);
                        m_CommandBuffer.AddComponent(unfilteredChunkIndex, entity2, default(Deleted));
                        continue;
                    }

                    Entity household = householdMember.m_Household;
                    Citizen citizen = m_CitizenDatas[owner];
                    Entity entity = Entity.Null;

                    if (m_PropertyRenters.TryGetComponent(household, out var renter))
                    {
                        entity = renter.m_Property;
                    }
                    else if (hasCurrentBuilding && (citizen.m_State & CitizenFlags.Commuter) != CitizenFlags.None)
                    {
                        entity = nativeArray4[i].m_CurrentBuilding;
                    }
                    else if (m_HomelessHouseholds.TryGetComponent(household, out var homeless))
                    {
                        entity = homeless.m_TempHome;
                    }

                    if (entity != Entity.Null
                        && m_Households.TryGetComponent(household, out Household household2)
                        && m_HouseholdCitizens.TryGetBuffer(household, out DynamicBuffer<HouseholdCitizen> dynamicBuffer))
                    {
                        int level = nativeArray3[i].m_Level;
                        int num = level;
                        int num2 = -1;

                        bool hasWorker = m_Workers.TryGetComponent(owner, out Worker worker);
                        bool isOutsideConnection = hasWorker && m_OutsideConnections.HasComponent(worker.m_Workplace);

                        if (hasWorker && !isOutsideConnection)
                        {
                            num2 = worker.m_Level;
                        }

                        if (num2 >= 0 && level <= num2)
                        {
                            m_CommandBuffer.SetComponentEnabled<HasJobSeeker>(unfilteredChunkIndex, owner, value: false);
                            m_CommandBuffer.AddComponent(unfilteredChunkIndex, entity2, default(Deleted));
                            continue;
                        }

                        while (num > num2 && m_FreeCache[num] <= 0)
                        {
                            num--;
                        }

                        if (num <= num2)
                        {
                            m_CommandBuffer.SetComponentEnabled<HasJobSeeker>(unfilteredChunkIndex, owner, value: false);
                            m_CommandBuffer.AddComponent(unfilteredChunkIndex, entity2, default(Deleted));
                            continue;
                        }

                        float num3 = m_FreeCache[num];
                        float num4 = (float)m_EmployableByEducation[num] / num3;
                        if (num2 >= 0 && random.NextFloat(num4) > 2f)
                        {
                            m_CommandBuffer.SetComponentEnabled<HasJobSeeker>(unfilteredChunkIndex, owner, value: false);
                            m_CommandBuffer.AddComponent(unfilteredChunkIndex, entity2, default(Deleted));
                            continue;
                        }

                        m_CommandBuffer.AddComponent(unfilteredChunkIndex, entity2, new PathInformation
                        {
                            m_State = PathFlags.Pending
                        });

                        PathMethod pathMethod = PathMethod.Pedestrian | PathMethod.PublicTransportDay | PathMethod.PublicTransportNight;
                        if (CitizenUtils.HouseholdHasCar(household, m_OwnedVehicles, m_PersonalCars))
                        {
                            pathMethod |= PathMethod.Road | PathMethod.MediumRoad;
                        }

                        PathfindParameters parameters = new PathfindParameters
                        {
                            m_MaxSpeed = 111.111115f,
                            m_WalkSpeed = 1.6666667f,
                            m_Weights = CitizenUtils.GetPathfindWeights(citizen, household2, dynamicBuffer.Length),
                            m_Methods = pathMethod,
                            m_MaxCost = m_TripPriorityParameters.GetMaxCost(m_TripPriorityParameters.m_PriorityGoingToWork) * 1.1f,
                            m_PathfindFlags = (PathfindFlags.Simplified | PathfindFlags.IgnorePath)
                        };

                        SetupQueueTarget origin = new SetupQueueTarget
                        {
                            m_Type = SetupTargetType.CurrentLocation,
                            m_Methods = PathMethod.Pedestrian
                        };

                        SetupQueueTarget destination = new SetupQueueTarget
                        {
                            m_Type = SetupTargetType.JobSeekerTo,
                            m_Methods = PathMethod.Pedestrian,
                            m_Value = level + 5 * (num + 1),
                            m_Value2 = (isOutsideConnection ? 0f : num4)
                        };

                        if (nativeArray3[i].m_Outside > 0)
                        {
                            destination.m_Flags |= SetupTargetFlags.Export;
                        }
                        if (isOutsideConnection)
                        {
                            destination.m_Flags |= SetupTargetFlags.Import;
                        }

                        PathUtils.UpdateOwnedVehicleMethods(household, ref m_OwnedVehicles, ref parameters, ref origin, ref destination);
                        m_PathfindQueue.Enqueue(new SetupQueueItem(entity2, parameters, origin, destination));
                    }
                    else
                    {
                        m_CommandBuffer.SetComponentEnabled<HasJobSeeker>(unfilteredChunkIndex, owner, value: false);
                        m_CommandBuffer.AddComponent(unfilteredChunkIndex, entity2, default(Deleted));
                    }
                }
            }

            void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
            }
        }

        [BurstCompile]
        private struct StartWorkingJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public ComponentTypeHandle<Owner> m_OwnerType;

            [ReadOnly]
            public ComponentTypeHandle<JobSeeker> m_JobSeekerType;

            [ReadOnly]
            public ComponentTypeHandle<PathInformation> m_PathInfoType;

            [ReadOnly]
            public ComponentLookup<Citizen> m_Citizens;

            [ReadOnly]
            public ComponentLookup<Deleted> m_Deleteds;

            public BufferLookup<Employee> m_EmployeeBuffers;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_Prefabs;

            [ReadOnly]
            public ComponentLookup<WorkplaceData> m_WorkplaceDatas;

            public ComponentLookup<FreeWorkplaces> m_FreeWorkplaces;

            [ReadOnly]
            public ComponentLookup<Worker> m_Workers;

            [ReadOnly]
            public ComponentLookup<SpawnableBuildingData> m_SpawnableBuildings;

            [ReadOnly]
            public ComponentLookup<WorkProvider> m_WorkProviders;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            public NativeQueue<TriggerAction> m_TriggerBuffer;

            public EntityCommandBuffer m_CommandBuffer;

            public uint m_SimulationFrame;

            public NativeValue<int> m_StartedWorking;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Owner> nativeArray = chunk.GetNativeArray(ref m_OwnerType);
                NativeArray<PathInformation> nativeArray2 = chunk.GetNativeArray(ref m_PathInfoType);
                NativeArray<Entity> nativeArray3 = chunk.GetNativeArray(m_EntityType);
                NativeArray<JobSeeker> nativeArray4 = chunk.GetNativeArray(ref m_JobSeekerType);

                int num = 0;


                for (int j = 0; j < nativeArray3.Length; j++)
                {
                    if ((nativeArray2[j].m_State & PathFlags.Pending) != 0)
                    {
                        continue;
                    }

                    Entity e = nativeArray3[j];
                    Entity owner = nativeArray[j].m_Owner;

                    if (m_Citizens.TryGetComponent(owner, out Citizen citizen) && !m_Deleteds.HasComponent(owner))
                    {
                        Entity destination = nativeArray2[j].m_Destination;

                        if (m_Prefabs.TryGetComponent(destination, out var destPrefabRef) && m_EmployeeBuffers.HasBuffer(destination))
                        {
                            bool hasWorker = m_Workers.TryGetComponent(owner, out Worker worker);

                            if (!hasWorker || destination != worker.m_Workplace)
                            {
                                Entity prefab2 = destPrefabRef.m_Prefab;

                                if (m_WorkplaceDatas.TryGetComponent(prefab2, out WorkplaceData workplaceData)
                                    && m_WorkProviders.TryGetComponent(destination, out WorkProvider workProvider)
                                    && m_FreeWorkplaces.TryGetComponent(destination, out FreeWorkplaces freeWorkplaces)
                                    && freeWorkplaces.Count > 0)
                                {
                                        DynamicBuffer<Employee> employees = m_EmployeeBuffers[destination];

                                        Entity propertyEntity = m_PropertyRenters.TryGetComponent(destination, out var renter) ? renter.m_Property : destination;
                                        
                                        int buildingLevel = (m_Prefabs.TryGetComponent(propertyEntity, out var propertyPrefabRef)
                                            && m_SpawnableBuildings.TryGetComponent(propertyPrefabRef.m_Prefab, out var spawnable))
                                            ? spawnable.m_Level
                                            : 1;

                                        freeWorkplaces.Refresh(employees, workProvider.m_MaxWorkers, workplaceData.m_Complexity, buildingLevel);

                                        byte level2 = nativeArray4[j].m_Level;
                                        int bestFor = freeWorkplaces.GetBestFor(level2);

                                        if (bestFor >= 0)
                                        {
                                            Workshift shift = Workshift.Day;
                                            float num2 = new Random(1 + (m_SimulationFrame ^ citizen.m_PseudoRandom)).NextFloat();
                                            if (num2 < workplaceData.m_EveningShiftProbability)
                                            {
                                                shift = Workshift.Evening;
                                            }
                                            else if (num2 < workplaceData.m_EveningShiftProbability + workplaceData.m_NightShiftProbability)
                                            {
                                                shift = Workshift.Night;
                                            }

                                            employees.Add(new Employee
                                            {
                                                m_Worker = owner,
                                                m_Level = (byte)bestFor
                                            });

                                            Worker newWorker = new Worker
                                            {
                                                m_Workplace = destination,
                                                m_Level = (byte)bestFor,
                                                m_LastCommuteTime = nativeArray2[j].m_Duration,
                                                m_Shift = shift
                                            };

                                            if (hasWorker)
                                            {
                                                if (m_EmployeeBuffers.TryGetBuffer(worker.m_Workplace, out DynamicBuffer<Employee> oldEmployees))
                                                {
                                                    for (int k = 0; k < oldEmployees.Length; k++)
                                                    {
                                                        if (oldEmployees[k].m_Worker == owner)
                                                        {
                                                            oldEmployees.RemoveAtSwapBack(k);
                                                            break;
                                                        }
                                                    }

                                                    if (m_Prefabs.TryGetComponent(worker.m_Workplace, out var oldPrefabRef)
                                                        && m_WorkplaceDatas.TryGetComponent(oldPrefabRef.m_Prefab, out WorkplaceData oldWorkplaceData)
                                                        && m_WorkProviders.TryGetComponent(worker.m_Workplace, out WorkProvider oldWorkProvider)
                                                        && m_FreeWorkplaces.TryGetComponent(worker.m_Workplace, out FreeWorkplaces oldFreeWorkplaces))
                                                    {
                                                        Entity oldProperty = m_PropertyRenters.TryGetComponent(worker.m_Workplace, out var oldRenter)
                                                            ? oldRenter.m_Property
                                                            : worker.m_Workplace;
                                                        int oldBuildingLevel = (m_Prefabs.TryGetComponent(oldProperty, out var oldPropPrefab)
                                                            && m_SpawnableBuildings.TryGetComponent(oldPropPrefab.m_Prefab, out var oldSpawnable))
                                                            ? oldSpawnable.m_Level
                                                            : 1;

                                                        oldFreeWorkplaces.Refresh(oldEmployees, oldWorkProvider.m_MaxWorkers, oldWorkplaceData.m_Complexity, oldBuildingLevel);
                                                        m_FreeWorkplaces[worker.m_Workplace] = oldFreeWorkplaces;
                                                    }
                                                }
                                                m_CommandBuffer.SetComponent<Worker>(owner, newWorker);
                                            }
                                            else
                                            {
                                                m_CommandBuffer.AddComponent(owner, newWorker);
                                            }

                                            num++;
                                            m_TriggerBuffer.Enqueue(new TriggerAction(TriggerType.CitizenStartedWorking, Entity.Null, owner, destination));


                                            freeWorkplaces.Refresh(employees, workProvider.m_MaxWorkers, workplaceData.m_Complexity, buildingLevel);
                                            m_FreeWorkplaces[destination] = freeWorkplaces;
                                        }
                                        else
                                        {
                                            m_FreeWorkplaces[destination] = freeWorkplaces;
                                        }
                                }
                            }
                        }
                        else if ((citizen.m_State & CitizenFlags.Commuter) != CitizenFlags.None && !m_Workers.HasComponent(owner))
                        {
                            m_CommandBuffer.AddComponent(owner, default(Deleted));
                            m_CommandBuffer.AddComponent(e, default(Deleted));
                            continue;
                        }
                        m_CommandBuffer.SetComponentEnabled<HasJobSeeker>(owner, value: false);
                    }
                    m_CommandBuffer.AddComponent(e, default(Deleted));
                }

                m_StartedWorking.value += num;
            }
        }

        private const int UPDATE_INTERVAL = 16;

        private EntityQuery m_JobSeekerQuery;

        private EntityQuery m_ResultsQuery;

        private EntityQuery m_FreeQuery;

        private EntityQuery m_TripPriorityParametersQuery;

        private SimulationSystem m_SimulationSystem;

        private TriggerSystem m_TriggerSystem;

        private CountHouseholdDataSystem m_CountHouseholdDataSystem;

        private PathfindSetupSystem m_PathfindSetupSystem;

        private EndFrameBarrier m_EndFrameBarrier;

        private NativeArray<int> m_FreeCache;

        [DebugWatchValue]
        private NativeValue<int> m_StartedWorking;

        [DebugWatchDeps]
        private JobHandle m_WriteDeps;

        public override int GetUpdateInterval(SystemUpdatePhase phase)
        {
            return 16;
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_EndFrameBarrier = base.World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_PathfindSetupSystem = base.World.GetOrCreateSystemManaged<PathfindSetupSystem>();
            m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
            m_TriggerSystem = base.World.GetOrCreateSystemManaged<TriggerSystem>();
            m_CountHouseholdDataSystem = base.World.GetOrCreateSystemManaged<CountHouseholdDataSystem>();
            m_FreeQuery = SystemAPI.QueryBuilder()
                .WithAll<FreeWorkplaces>()
                .WithNone<Destroyed, Temp, Deleted>()
                .Build();
            m_StartedWorking = new NativeValue<int>(Allocator.Persistent);
            m_JobSeekerQuery = SystemAPI.QueryBuilder()
                .WithAllRW<JobSeeker>()
                .WithAll<Owner>()
                .WithNone<PathInformation, Deleted>()
                .Build();
            m_ResultsQuery = SystemAPI.QueryBuilder()
                .WithAllRW<JobSeeker>()
                .WithAll<Owner, PathInformation>()
                .WithNone<Deleted>()
                .Build();
            m_FreeCache = new NativeArray<int>(5, Allocator.Persistent);
            m_TripPriorityParametersQuery = GetEntityQuery(ComponentType.ReadOnly<TripPriorityParametersData>());
            RequireAnyForUpdate(m_JobSeekerQuery, m_ResultsQuery);
            RequireForUpdate(m_TripPriorityParametersQuery);
        }

        protected override void OnDestroy()
        {
            CompleteDependency();
            m_WriteDeps.Complete();
            m_StartedWorking.Dispose();
            m_FreeCache.Dispose();
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            if (!m_JobSeekerQuery.IsEmptyIgnoreFilter && !m_CountHouseholdDataSystem.IsCountDataNotReady())
            {
                ClearFreeCacheJob clearJob = new ClearFreeCacheJob
                {
                    m_FreeCache = m_FreeCache
                };
                JobHandle clearHandle = clearJob.Schedule(base.Dependency);

                CalculateFreeWorkplaceJob freeJob = new CalculateFreeWorkplaceJob
                {
                    m_FreeWorkplacesType = SystemAPI.GetComponentTypeHandle<FreeWorkplaces>(isReadOnly: true),
                    m_FreeCache = m_FreeCache
                };
                JobHandle job = JobChunkExtensions.Schedule(freeJob, m_FreeQuery, clearHandle);

                FindJobJob jobData = new FindJobJob
                {
                    m_EntityType = SystemAPI.GetEntityTypeHandle(),
                    m_JobSeekerType = SystemAPI.GetComponentTypeHandle<JobSeeker>(isReadOnly: true),
                    m_OwnerType = SystemAPI.GetComponentTypeHandle<Owner>(isReadOnly: true),
                    m_CurrentBuildingType = SystemAPI.GetComponentTypeHandle<CurrentBuilding>(isReadOnly: true),
                    m_HouseholdMembers = SystemAPI.GetComponentLookup<HouseholdMember>(isReadOnly: true),
                    m_PropertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(isReadOnly: true),
                    m_CitizenDatas = SystemAPI.GetComponentLookup<Citizen>(isReadOnly: true),
                    m_Workers = SystemAPI.GetComponentLookup<Worker>(isReadOnly: true),
                    m_Households = SystemAPI.GetComponentLookup<Household>(isReadOnly: true),
                    m_HomelessHouseholds = SystemAPI.GetComponentLookup<HomelessHousehold>(isReadOnly: true),
                    m_OutsideConnections = SystemAPI.GetComponentLookup<Game.Objects.OutsideConnection>(isReadOnly: true),
                    m_Deleteds = SystemAPI.GetComponentLookup<Deleted>(isReadOnly: true),
                    m_HouseholdCitizens = SystemAPI.GetBufferLookup<HouseholdCitizen>(isReadOnly: true),
                    m_OwnedVehicles = SystemAPI.GetBufferLookup<OwnedVehicle>(isReadOnly: true),
                    m_PersonalCars = SystemAPI.GetComponentLookup<Game.Vehicles.PersonalCar>(isReadOnly: true),
                    m_PathfindQueue = m_PathfindSetupSystem.GetQueue(this, 80, 16).AsParallelWriter(),
                    m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                    m_FreeCache = m_FreeCache,
                    m_EmployableByEducation = m_CountHouseholdDataSystem.GetEmployables(out var deps),
                    m_RandomSeed = RandomSeed.Next(),
                    m_TripPriorityParameters = m_TripPriorityParametersQuery.GetSingleton<TripPriorityParametersData>()
                };
                base.Dependency = JobChunkExtensions.ScheduleParallel(jobData, m_JobSeekerQuery, JobHandle.CombineDependencies(job, base.Dependency, deps));
                m_PathfindSetupSystem.AddQueueWriter(base.Dependency);
                m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
                m_CountHouseholdDataSystem.AddHouseholdDataReader(base.Dependency);
            }
            if (!m_ResultsQuery.IsEmptyIgnoreFilter)
            {
                StartWorkingJob jobData2 = new StartWorkingJob
                {
                    m_EntityType = SystemAPI.GetEntityTypeHandle(),
                    m_JobSeekerType = SystemAPI.GetComponentTypeHandle<JobSeeker>(isReadOnly: true),
                    m_OwnerType = SystemAPI.GetComponentTypeHandle<Owner>(isReadOnly: true),
                    m_PathInfoType = SystemAPI.GetComponentTypeHandle<PathInformation>(isReadOnly: true),
                    m_Citizens = SystemAPI.GetComponentLookup<Citizen>(isReadOnly: true),
                    m_Prefabs = SystemAPI.GetComponentLookup<PrefabRef>(isReadOnly: true),
                    m_EmployeeBuffers = SystemAPI.GetBufferLookup<Employee>(isReadOnly: false),
                    m_FreeWorkplaces = SystemAPI.GetComponentLookup<FreeWorkplaces>(isReadOnly: false),
                    m_WorkplaceDatas = SystemAPI.GetComponentLookup<WorkplaceData>(isReadOnly: true),
                    m_Deleteds = SystemAPI.GetComponentLookup<Deleted>(isReadOnly: true),
                    m_Workers = SystemAPI.GetComponentLookup<Worker>(isReadOnly: true),
                    m_PropertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(isReadOnly: true),
                    m_SpawnableBuildings =  SystemAPI.GetComponentLookup<SpawnableBuildingData>(isReadOnly: true),
                    m_WorkProviders = SystemAPI.GetComponentLookup<WorkProvider>(isReadOnly: true),
                    m_TriggerBuffer = m_TriggerSystem.CreateActionBuffer(),
                    m_SimulationFrame = m_SimulationSystem.frameIndex,
                    m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer(),
                    m_StartedWorking = m_StartedWorking
                };
                base.Dependency = JobChunkExtensions.Schedule(jobData2, m_ResultsQuery, base.Dependency);
                m_TriggerSystem.AddActionBufferWriter(base.Dependency);
                m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
                m_WriteDeps = JobHandle.CombineDependencies(base.Dependency, m_WriteDeps);
            }
        }
    }
}