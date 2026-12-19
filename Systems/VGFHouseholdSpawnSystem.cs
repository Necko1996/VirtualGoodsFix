using Colossal.Entities;
using Game;
using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace VirtualGoodsFix.Systems
{
    public partial class VGFHouseholdSpawnSystem : GameSystemBase
    {
        [BurstCompile]
        private struct SpawnHouseholdJob : IJob
        {
            [ReadOnly]
            public NativeList<Entity> m_PrefabEntities;

            [ReadOnly]
            public NativeList<ArchetypeData> m_Archetypes;

            [ReadOnly]
            public NativeList<Entity> m_OutsideConnectionEntities;

            [ReadOnly]
            public ComponentLookup<Population> m_Populations;

            [ReadOnly]
            public ComponentLookup<HouseholdData> m_HouseholdDatas;

            [ReadOnly]
            public ComponentLookup<DynamicHousehold> m_Dynamics;

            [ReadOnly]
            public ComponentLookup<OutsideConnectionData> m_OutsideConnectionDatas;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_PrefabRefs;

            [ReadOnly]
            public DemandParameterData m_DemandParameterData;

            public Entity m_City;

            public EntityCommandBuffer m_CommandBuffer;

            public int m_Demand;

            public Unity.Mathematics.Random m_Random;

            [ReadOnly]
            public NativeArray<int> m_LowFactors;

            [ReadOnly]
            public NativeArray<int> m_MedFactors;

            [ReadOnly]
            public NativeArray<int> m_HiFactors;

            [ReadOnly]
            public NativeArray<int> m_StudyPositions;

            private bool IsValidStudyPrefab(Entity householdPrefab)
            {
                HouseholdData householdData = m_HouseholdDatas[householdPrefab];
                if ((m_StudyPositions[1] + m_StudyPositions[2] <= 0 || !m_Random.NextBool()) && m_StudyPositions[3] + m_StudyPositions[4] > 0)
                {
                    return householdData.m_StudentCount > 0;
                }
                if (m_StudyPositions[1] + m_StudyPositions[2] > 0)
                {
                    return householdData.m_ChildCount > 0;
                }
                return false;
            }

            public void Execute()
            {
                Population population = m_Populations[m_City];
                int max = Mathf.RoundToInt(300f / math.clamp(m_DemandParameterData.m_HouseholdSpawnSpeedFactor * math.log(1f + 0.001f * (float)population.m_Population), 0.5f, 20f));
                int num = m_Random.NextInt(max);
                int num2 = 0;
                while (num < m_Demand)
                {
                    num2++;
                    m_Demand -= num;
                    num = m_Random.NextInt(max);
                }
                if (num2 == 0)
                {
                    return;
                }
                int y = m_LowFactors[6] + m_MedFactors[6] + m_HiFactors[6];
                int y2 = m_LowFactors[12] + m_MedFactors[12] + m_HiFactors[12];
                y = math.max(0, y);
                y2 = math.max(0, y2);
                float num3 = (float)y2 / (float)(y2 + y);
                for (int i = 0; i < num2; i++)
                {
                    int num4 = 0;
                    bool flag = m_Random.NextFloat() < num3;
                    for (int j = 0; j < m_PrefabEntities.Length; j++)
                    {
                        if (IsValidStudyPrefab(m_PrefabEntities[j]) == flag)
                        {
                            num4 += m_HouseholdDatas[m_PrefabEntities[j]].m_Weight;
                        }
                    }
                    num4 = m_Random.NextInt(num4);
                    int index = 0;
                    for (int k = 0; k < m_PrefabEntities.Length; k++)
                    {
                        if (IsValidStudyPrefab(m_PrefabEntities[k]) == flag)
                        {
                            num4 -= m_HouseholdDatas[m_PrefabEntities[k]].m_Weight;
                        }
                        if (num4 < 0)
                        {
                            index = k;
                            break;
                        }
                    }
                    Entity prefab = m_PrefabEntities[index];
                    ArchetypeData archetypeData = m_Archetypes[index];
                    Entity e = m_CommandBuffer.CreateEntity(archetypeData.m_Archetype);
                    PrefabRef component = new PrefabRef
                    {
                        m_Prefab = prefab
                    };
                    m_CommandBuffer.SetComponent(e, component);
                    if (m_OutsideConnectionEntities.Length > 0 && BuildingUtils.GetRandomOutsideConnectionByParameters(ref m_OutsideConnectionEntities, ref m_OutsideConnectionDatas, ref m_PrefabRefs, m_Random, m_DemandParameterData.m_CitizenOCSpawnParameters, out var result))
                    {
                        CurrentBuilding component2 = new CurrentBuilding
                        {
                            m_CurrentBuilding = result
                        };
                        m_CommandBuffer.AddComponent(e, component2);
                    }
                    else
                    {
                        m_CommandBuffer.AddComponent<Deleted>(e, default);
                    }
                }
            }
        }

        private const int UPDATE_INTERVAL = 16;

        public static readonly int kMaxWaitingUnhousedHouseholds = 256;

        private EntityQuery m_UnhousedHouseholdQuery;

        private EntityQuery m_HouseholdPrefabQuery;

        private EntityQuery m_OutsideConnectionQuery;

        private EntityQuery m_DemandParameterQuery;

        private ResidentialDemandSystem m_ResidentialDemandSystem;

        private EndFrameBarrier m_EndFrameBarrier;

        private SimulationSystem m_SimulationSystem;

        private CountStudyPositionsSystem m_CountStudyPositionsSystem;

        private CitySystem m_CitySystem;

        public override int GetUpdateInterval(SystemUpdatePhase phase)
        {
            return UPDATE_INTERVAL;
        }

        protected override void OnCreate()
        {
            base.OnCreate();

            m_ResidentialDemandSystem = World.GetOrCreateSystemManaged<ResidentialDemandSystem>();
            m_EndFrameBarrier = World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_CountStudyPositionsSystem = World.GetOrCreateSystemManaged<CountStudyPositionsSystem>();

            m_HouseholdPrefabQuery = SystemAPI.QueryBuilder()
                .WithAll<ArchetypeData, HouseholdData>()
                .WithNone<DynamicHousehold>()
                .Build();

            m_UnhousedHouseholdQuery = SystemAPI.QueryBuilder()
                .WithAll<Household>()
                .WithNone<PropertyRenter, HomelessHousehold, MovingAway, TouristHousehold, CommuterHousehold>()
                .WithNone<Deleted, Temp>()
                .Build();

            m_OutsideConnectionQuery = SystemAPI.QueryBuilder()
                .WithAll<Game.Objects.OutsideConnection>()
                .WithNone<Game.Objects.ElectricityOutsideConnection, Game.Objects.WaterPipeOutsideConnection, Temp, Deleted>()
                .Build();

            m_DemandParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<DemandParameterData>()
                .Build();

            RequireForUpdate(m_HouseholdPrefabQuery);
            RequireForUpdate(m_OutsideConnectionQuery);
        }

        protected override void OnUpdate()
        {
            JobHandle jobHandle = Dependency;
            int householdDemand = m_ResidentialDemandSystem.householdDemand;
            if (householdDemand > 0 && m_UnhousedHouseholdQuery.CalculateEntityCount() < kMaxWaitingUnhousedHouseholds)
            {
                NativeArray<int> lowDensityDemandFactors = m_ResidentialDemandSystem.GetLowDensityDemandFactors(out var deps);
                NativeArray<int> mediumDensityDemandFactors = m_ResidentialDemandSystem.GetMediumDensityDemandFactors(out var deps2);
                NativeArray<int> highDensityDemandFactors = m_ResidentialDemandSystem.GetHighDensityDemandFactors(out var deps3);
                jobHandle = IJobExtensions.Schedule(new SpawnHouseholdJob
                {
                    m_PrefabEntities = m_HouseholdPrefabQuery.ToEntityListAsync(World.UpdateAllocator.ToAllocator, out var outJobHandle),
                    m_Archetypes = m_HouseholdPrefabQuery.ToComponentDataListAsync<ArchetypeData>(World.UpdateAllocator.ToAllocator, out var outJobHandle2),
                    m_OutsideConnectionEntities = m_OutsideConnectionQuery.ToEntityListAsync(World.UpdateAllocator.ToAllocator, out var outJobHandle3),
                    m_HouseholdDatas = SystemAPI.GetComponentLookup<HouseholdData>(isReadOnly: true),
                    m_Dynamics = SystemAPI.GetComponentLookup<DynamicHousehold>(isReadOnly: true),
                    m_Populations = SystemAPI.GetComponentLookup<Population>(isReadOnly: true),
                    m_OutsideConnectionDatas = SystemAPI.GetComponentLookup<OutsideConnectionData>(isReadOnly: true),
                    m_PrefabRefs = SystemAPI.GetComponentLookup<PrefabRef>(isReadOnly: true),
                    m_DemandParameterData = m_DemandParameterQuery.GetSingleton<DemandParameterData>(),
                    m_LowFactors = lowDensityDemandFactors,
                    m_MedFactors = mediumDensityDemandFactors,
                    m_HiFactors = highDensityDemandFactors,
                    m_StudyPositions = m_CountStudyPositionsSystem.GetStudyPositionsByEducation(out var deps4),
                    m_City = m_CitySystem.City,
                    m_Demand = householdDemand,
                    m_Random = RandomSeed.Next().GetRandom((int)m_SimulationSystem.frameIndex),
                    m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer()
                }, JobUtils.CombineDependencies(outJobHandle, outJobHandle2, jobHandle, outJobHandle3, deps, deps2, deps3, deps4));
                m_ResidentialDemandSystem.AddReader(jobHandle);
                m_EndFrameBarrier.AddJobHandleForProducer(jobHandle);
            }
            Dependency = jobHandle;
        }
    }
}