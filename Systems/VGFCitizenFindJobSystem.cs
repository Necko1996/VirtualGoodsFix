using Game;
using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.Common;
using Game.Companies;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace VirtualGoodsFix.Systems
{
    public partial class VGFCitizenFindJobSystem : GameSystemBase
    {
        [BurstCompile]
        private struct CitizenFindJobJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            public ComponentTypeHandle<Citizen> m_CitizenType;

            [ReadOnly]
            public ComponentTypeHandle<CurrentBuilding> m_CurrentBuildingType;

            [ReadOnly]
            public ComponentTypeHandle<Worker> m_WorkerType;

            [ReadOnly]
            public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

            [ReadOnly]
            public ComponentLookup<HouseholdMember> m_HouseholdMembers;

            [ReadOnly]
            public ComponentLookup<Household> m_Households;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            [ReadOnly]
            public ComponentLookup<TouristHousehold> m_TouristHouseholds;

            [ReadOnly]
            public ComponentLookup<HomelessHousehold> m_HomelessHouseholds;

            [ReadOnly]
            public ComponentLookup<MovingAway> m_MovingAways;

            [ReadOnly]
            public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

            [ReadOnly]
            public ComponentLookup<HasJobSeeker> m_HasJobSeekers;

            [ReadOnly]
            public Workplaces m_AvailableWorkspacesByLevel;

            [ReadOnly]
            public NativeArray<int> m_EmployableByEducation;

            [ReadOnly]
            public uint m_SimulationFrame;

            [ReadOnly]
            public uint m_UpdateFrameIndex;

            [ReadOnly]
            public bool m_IsUnemployedFindJob;

            [ReadOnly]
            public float m_SwitchJobRate;

            [ReadOnly]
            public RandomSeed m_RandomSeed;

            public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                if (chunk.GetSharedComponent(m_UpdateFrameType).m_Index != m_UpdateFrameIndex)
                {
                    return;
                }

                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                NativeArray<Citizen> citizens = chunk.GetNativeArray(ref m_CitizenType);
                NativeArray<CurrentBuilding> currentBuildings = chunk.GetNativeArray(ref m_CurrentBuildingType);
                NativeArray<Worker> workers = default;
                if (!m_IsUnemployedFindJob)
                {
                    workers = chunk.GetNativeArray(ref m_WorkerType);
                }

                bool hasCurrentBuilding = chunk.Has(ref m_CurrentBuildingType);
                Random random = m_RandomSeed.GetRandom(unfilteredChunkIndex);
                float unemploymentDelta = 1f / kUpdatesPerDay;

                for (int i = 0; i < entities.Length; i++)
                {
                    Entity citizenEntity = entities[i];
                    Citizen citizen = citizens[i];
                    CitizenAge age = citizen.GetAge();

                    if (age == CitizenAge.Child || age == CitizenAge.Elderly)
                    {
                        if (citizen.m_UnemploymentTimeCounter != 0f)
                        {
                            citizen.m_UnemploymentTimeCounter = 0f;
                            citizens[i] = citizen;
                        }
                        continue;
                    }

                    if (!m_HouseholdMembers.TryGetComponent(citizenEntity, out HouseholdMember householdMember))
                    {
                        continue;
                    }

                    //Entity household = householdMember.m_Household;
                    //if (m_MovingAways.HasComponent(household))
                    //{
                    //    continue;
                    //}

                    Entity household = householdMember.m_Household;
                    bool isCommuter = (citizen.m_State & CitizenFlags.Commuter) != CitizenFlags.None;
                    if (!m_Households.TryGetComponent(household, out Household householdData)
                        || m_MovingAways.HasComponent(household)
                        || (!isCommuter && (householdData.m_Flags & HouseholdFlags.MovedIn) == 0))
                    {
                        continue;
                    }

                    float cooldownMultiplier = m_IsUnemployedFindJob ? 1f : 3f;
                    uint cooldownFrames = (uint)(random.NextInt(kJobSeekCoolDownMin, kJobSeekCoolDownMax) * cooldownMultiplier);

                    bool hasJobSeekerComponent = m_HasJobSeekers.TryGetComponent(citizenEntity, out HasJobSeeker hasJobSeeker);
                    if (hasJobSeekerComponent && hasJobSeeker.m_LastJobSeekFrameIndex + cooldownFrames > m_SimulationFrame)
                    {
                        if (m_IsUnemployedFindJob)
                        {
                            citizen.m_UnemploymentTimeCounter += unemploymentDelta;
                            citizens[i] = citizen;
                        }
                        continue;
                    }

                    int educationLevel = citizen.GetEducationLevel();
                    if (m_IsUnemployedFindJob)
                    {
                        citizen.m_UnemploymentTimeCounter += unemploymentDelta;
                        citizens[i] = citizen;

                        int availableJobs = 0;
                        //int lowestOpenLevel = -1;
                        for (int j = 0; j <= educationLevel; j++)
                        {
                            if (m_AvailableWorkspacesByLevel[j] > 0)
                            {
                                //if (lowestOpenLevel < 0)
                                //{
                                //    lowestOpenLevel = j;
                                //}
                                availableJobs += m_AvailableWorkspacesByLevel[j];
                            }
                        }

                        if (availableJobs <= 0 || availableJobs < random.NextInt(100))
                        {
                            PutOnCooldown(unfilteredChunkIndex, citizenEntity, hasJobSeekerComponent);
                            continue;
                        }
                        //if (availableJobs <= 0)
                        //{
                        //    PutOnCooldown(unfilteredChunkIndex, citizenEntity, hasJobSeekerComponent);
                        //    continue;
                        //}

                        //int employables = 0;
                        //for (int j = lowestOpenLevel; j <= educationLevel; j++)
                        //{
                        //    if (m_EmployableByEducation[j] > 0)
                        //    {
                        //        employables += m_EmployableByEducation[j];
                        //    }
                        //}

                        //int maxCandidates = availableJobs * kOversampleFactor;
                        //if (employables > maxCandidates && random.NextInt(employables) >= maxCandidates)
                        //{
                        //    PutOnCooldown(unfilteredChunkIndex, citizenEntity, hasJobSeekerComponent);
                        //    continue;
                        //}
                    }
                    else
                    {
                        if (citizen.m_UnemploymentTimeCounter != 0f)
                        {
                            citizen.m_UnemploymentTimeCounter = 0f;
                            citizens[i] = citizen;
                        }

                        //if (random.NextFloat(1f) >= m_SwitchJobRate)
                        //{
                        //    continue;
                        //}

                        Worker worker = workers[i];
                        if (worker.m_Workplace == Entity.Null)
                        {
                            continue;
                        }
                        int currentLevel = !m_OutsideConnections.HasComponent(worker.m_Workplace) ? worker.m_Level : -1;
                        if (currentLevel >= educationLevel)
                        {
                            continue;
                        }

                        bool isOutsideWorker = currentLevel < 0;
                        float switchChance = isOutsideWorker ? math.max(m_SwitchJobRate, 0.25f) : m_SwitchJobRate;
                        if (random.NextFloat(1f) >= switchChance)
                        {
                            continue;
                        }

                        //if (currentLevel >= 0 && m_EmployableByEducation[currentLevel] < 50 && random.NextFloat(1f) > 0.35f)
                        //{
                        //    PutOnCooldown(unfilteredChunkIndex, citizenEntity, hasJobSeekerComponent);
                        //    continue;
                        //}

                        if (currentLevel >= 0)
                        {
                            int backfillEmployables = 0;
                            for (int j = currentLevel; j <= 4; j++)
                            {
                                if (m_EmployableByEducation[j] > 0)
                                {
                                    backfillEmployables += m_EmployableByEducation[j];
                                }
                            }

                            if (backfillEmployables < 50 && random.NextFloat(1f) > 0.35f)
                            {
                                PutOnCooldown(unfilteredChunkIndex, citizenEntity, hasJobSeekerComponent);
                                continue;
                            }
                        }

                        int betterJobs = 0;
                        for (int k = currentLevel + 1; k <= educationLevel; k++)
                        {
                            if (m_AvailableWorkspacesByLevel[k] > 0)
                            {
                                betterJobs += m_AvailableWorkspacesByLevel[k];
                            }
                        }

                        if (isOutsideWorker)
                        {
                            if (betterJobs <= 0)
                            {
                                PutOnCooldown(unfilteredChunkIndex, citizenEntity, hasJobSeekerComponent);
                                continue;
                            }
                        }
                        else if(betterJobs <= 100 || betterJobs < random.NextInt(500))
                        {
                            PutOnCooldown(unfilteredChunkIndex, citizenEntity, hasJobSeekerComponent);
                            continue;
                        }
                    }

                    Entity originBuilding = Entity.Null;
                    if (!m_TouristHouseholds.HasComponent(household) && m_PropertyRenters.TryGetComponent(household, out PropertyRenter renter))
                    {
                        originBuilding = renter.m_Property;
                    }
                    else if (m_HomelessHouseholds.TryGetComponent(household, out HomelessHousehold homeless))
                    {
                        originBuilding = homeless.m_TempHome;
                    }
                    else if (hasCurrentBuilding && isCommuter)
                    {
                        originBuilding = currentBuildings[i].m_CurrentBuilding;
                    }

                    if (originBuilding != Entity.Null)
                    {
                        Entity seekerEntity = m_CommandBuffer.CreateEntity(unfilteredChunkIndex);
                        m_CommandBuffer.AddComponent(unfilteredChunkIndex, seekerEntity, new Owner
                        {
                            m_Owner = citizenEntity
                        });
                        m_CommandBuffer.AddComponent(unfilteredChunkIndex, seekerEntity, new JobSeeker
                        {
                            m_Level = (byte)educationLevel,
                            m_Outside = (byte)(isCommuter ? 1 : 0)
                        });
                        m_CommandBuffer.AddComponent(unfilteredChunkIndex, seekerEntity, new CurrentBuilding
                        {
                            m_CurrentBuilding = originBuilding
                        });
                        m_CommandBuffer.SetComponentEnabled<HasJobSeeker>(unfilteredChunkIndex, citizenEntity, value: true);
                        m_CommandBuffer.SetComponent(unfilteredChunkIndex, citizenEntity, new HasJobSeeker
                        {
                            m_Seeker = seekerEntity,
                            m_LastJobSeekFrameIndex = m_SimulationFrame
                        });
                    }
                    else
                    {
                        PutOnCooldown(unfilteredChunkIndex, citizenEntity, hasJobSeekerComponent);
                    }
                }
            }

            private void PutOnCooldown(int chunkIndex, Entity citizenEntity, bool hasJobSeekerComponent)
            {
                if (hasJobSeekerComponent)
                {
                    m_CommandBuffer.SetComponent(chunkIndex, citizenEntity, new HasJobSeeker
                    {
                        m_Seeker = Entity.Null,
                        m_LastJobSeekFrameIndex = m_SimulationFrame
                    });
                }
                else
                {
                    m_CommandBuffer.AddComponent(chunkIndex, citizenEntity, new HasJobSeeker
                    {
                        m_Seeker = Entity.Null,
                        m_LastJobSeekFrameIndex = m_SimulationFrame
                    });
                    m_CommandBuffer.SetComponentEnabled<HasJobSeeker>(chunkIndex, citizenEntity, value: false);
                }
            }

            void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
            }
        }

        public static readonly int kUpdatesPerDay = 256;
        public static readonly int kJobSeekCoolDownMax = 10000;
        public static readonly int kJobSeekCoolDownMin = 5000;
        public static readonly int kOversampleFactor = 3;

        private EndFrameBarrier m_EndFrameBarrier;
        private EntityQuery m_UnemployedQuery;
        private EntityQuery m_EmployedQuery;
        private SimulationSystem m_SimulationSystem;
        private CountWorkplacesSystem m_CountWorkplacesSystem;
        private CountHouseholdDataSystem m_CountHouseholdDataSystem;

        public override int GetUpdateInterval(SystemUpdatePhase phase)
        {
            return 262144 / (kUpdatesPerDay * 16);
        }

        protected override void OnCreate()
        {
            base.OnCreate();

            m_UnemployedQuery = SystemAPI.QueryBuilder()
                .WithAll<Citizen, HouseholdMember>()
                .WithNone<Temp, Worker, Game.Citizens.Student, HasJobSeeker, HasSchoolSeeker, HealthProblem, Deleted>()
                .Build();

            m_EmployedQuery = SystemAPI.QueryBuilder()
                .WithAll<Citizen, HouseholdMember, Worker>()
                .WithNone<Temp, Game.Citizens.Student, HasJobSeeker, HasSchoolSeeker, HealthProblem, Deleted>()
                .Build();

            m_EndFrameBarrier = base.World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
            m_CountWorkplacesSystem = base.World.GetOrCreateSystemManaged<CountWorkplacesSystem>();
            m_CountHouseholdDataSystem = base.World.GetOrCreateSystemManaged<CountHouseholdDataSystem>();

            RequireForUpdate<CitizenParametersData>();
            RequireForUpdate(m_UnemployedQuery);
        }

        protected override void OnUpdate()
        {
            if (m_CountHouseholdDataSystem.IsCountDataNotReady())
            {
                return;
            }

            uint updateFrame = SimulationUtils.GetUpdateFrame(m_SimulationSystem.frameIndex, kUpdatesPerDay, 16);
            float switchJobRate = SystemAPI.GetSingleton<CitizenParametersData>().m_SwitchJobRate;
            NativeArray<int> employableByEducation = m_CountHouseholdDataSystem.GetEmployables(out JobHandle employableDeps);
            JobHandle inputDeps = JobHandle.CombineDependencies(base.Dependency, employableDeps);

            EntityTypeHandle entityType = SystemAPI.GetEntityTypeHandle();
            ComponentTypeHandle<Citizen> citizenType = SystemAPI.GetComponentTypeHandle<Citizen>(isReadOnly: false);
            ComponentTypeHandle<CurrentBuilding> currentBuildingType = SystemAPI.GetComponentTypeHandle<CurrentBuilding>(isReadOnly: true);
            ComponentTypeHandle<Worker> workerType = SystemAPI.GetComponentTypeHandle<Worker>(isReadOnly: true);
            SharedComponentTypeHandle<UpdateFrame> updateFrameType = SystemAPI.GetSharedComponentTypeHandle<UpdateFrame>();

            ComponentLookup<HouseholdMember> householdMembers = SystemAPI.GetComponentLookup<HouseholdMember>(isReadOnly: true);
            ComponentLookup<Household> households = SystemAPI.GetComponentLookup<Household>(isReadOnly: true);
            ComponentLookup<PropertyRenter> propertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(isReadOnly: true);
            ComponentLookup<TouristHousehold> touristHouseholds = SystemAPI.GetComponentLookup<TouristHousehold>(isReadOnly: true);
            ComponentLookup<HomelessHousehold> homelessHouseholds = SystemAPI.GetComponentLookup<HomelessHousehold>(isReadOnly: true);
            ComponentLookup<MovingAway> movingAways = SystemAPI.GetComponentLookup<MovingAway>(isReadOnly: true);
            ComponentLookup<Game.Objects.OutsideConnection> outsideConnections = SystemAPI.GetComponentLookup<Game.Objects.OutsideConnection>(isReadOnly: true);
            ComponentLookup<HasJobSeeker> hasJobSeekers = SystemAPI.GetComponentLookup<HasJobSeeker>(isReadOnly: true);

            CitizenFindJobJob unemployedJob = new CitizenFindJobJob
            {
                m_EntityType = entityType,
                m_CitizenType = citizenType,
                m_CurrentBuildingType = currentBuildingType,
                m_WorkerType = workerType,
                m_UpdateFrameType = updateFrameType,
                m_HouseholdMembers = householdMembers,
                m_Households = households,
                m_PropertyRenters = propertyRenters,
                m_TouristHouseholds = touristHouseholds,
                m_HomelessHouseholds = homelessHouseholds,
                m_MovingAways = movingAways,
                m_OutsideConnections = outsideConnections,
                m_HasJobSeekers = hasJobSeekers,
                m_IsUnemployedFindJob = true,
                m_SwitchJobRate = switchJobRate,
                m_UpdateFrameIndex = updateFrame,
                m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                m_RandomSeed = RandomSeed.Next(),
                m_AvailableWorkspacesByLevel = m_CountWorkplacesSystem.GetFreeWorkplaces(),
                m_EmployableByEducation = employableByEducation,
                m_SimulationFrame = m_SimulationSystem.frameIndex
            };
            base.Dependency = JobChunkExtensions.ScheduleParallel(unemployedJob, m_UnemployedQuery, inputDeps);

            if (!m_EmployedQuery.IsEmpty)
            {
                CitizenFindJobJob employedJob = new CitizenFindJobJob
                {
                    m_EntityType = entityType,
                    m_CitizenType = citizenType,
                    m_CurrentBuildingType = currentBuildingType,
                    m_WorkerType = workerType,
                    m_UpdateFrameType = updateFrameType,
                    m_HouseholdMembers = householdMembers,
                    m_Households = households,
                    m_PropertyRenters = propertyRenters,
                    m_TouristHouseholds = touristHouseholds,
                    m_HomelessHouseholds = homelessHouseholds,
                    m_MovingAways = movingAways,
                    m_OutsideConnections = outsideConnections,
                    m_HasJobSeekers = hasJobSeekers,
                    m_IsUnemployedFindJob = false,
                    m_SwitchJobRate = switchJobRate,
                    m_UpdateFrameIndex = updateFrame,
                    m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                    m_RandomSeed = RandomSeed.Next(),
                    m_AvailableWorkspacesByLevel = m_CountWorkplacesSystem.GetFreeWorkplaces(),
                    m_EmployableByEducation = employableByEducation,
                    m_SimulationFrame = m_SimulationSystem.frameIndex
                };
                base.Dependency = JobChunkExtensions.ScheduleParallel(employedJob, m_EmployedQuery, base.Dependency);
            }

            m_CountHouseholdDataSystem.AddHouseholdDataReader(base.Dependency);
            m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
        }
    }
}