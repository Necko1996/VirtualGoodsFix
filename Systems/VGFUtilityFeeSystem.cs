using Colossal.Entities;
using Colossal.Mathematics;
using Game;
using Game.Areas;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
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
    public partial class VGFUtilityFeeSystem : GameSystemBase
    {
        [BurstCompile]
        private struct SellUtilitiesJob : IJobChunk
        {
            [ReadOnly]
            public ComponentTypeHandle<ElectricityConsumer> m_ElectricityConsumerType;

            [ReadOnly]
            public ComponentTypeHandle<WaterConsumer> m_WaterConsumerType;

            [ReadOnly]
            public BufferTypeHandle<Renter> m_RenterType;

            [ReadOnly]
            public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

            [NativeDisableParallelForRestriction]
            public BufferLookup<Resources> m_Resources;

            [ReadOnly]
            public BufferLookup<ServiceFee> m_Fees;

            public Entity m_City;

            public uint m_UpdateFrameIndex;

            public NativeQueue<ServiceFeeSystem.FeeEvent>.ParallelWriter m_FeeQueue;

            public RandomSeed m_RandomSeed;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                if (chunk.GetSharedComponent(m_UpdateFrameType).m_Index != m_UpdateFrameIndex)
                {
                    return;
                }
                Random random = m_RandomSeed.GetRandom(1 + unfilteredChunkIndex);
                random.NextUInt();
                NativeArray<ElectricityConsumer> nativeArray = chunk.GetNativeArray(ref m_ElectricityConsumerType);
                NativeArray<WaterConsumer> nativeArray2 = chunk.GetNativeArray(ref m_WaterConsumerType);
                BufferAccessor<Renter> bufferAccessor = chunk.GetBufferAccessor(ref m_RenterType);
                bool flag = nativeArray.Length != 0;
                bool flag2 = nativeArray2.Length != 0;
                float fee = ServiceFeeSystem.GetFee(PlayerResource.Electricity, m_Fees[m_City]);
                float fee2 = ServiceFeeSystem.GetFee(PlayerResource.Water, m_Fees[m_City]);
                float3 float5 = new float3(fee, fee2, fee2);
                float3 float6 = 0;
                for (int i = 0; i < chunk.Count; i++)
                {
                    DynamicBuffer<Renter> dynamicBuffer = bufferAccessor[i];
                    if (dynamicBuffer.Length <= 0)
                    {
                        continue;
                    }
                    float3 float7 = new float3(flag ? nativeArray[i].m_FulfilledConsumption : 0f, flag2 ? nativeArray2[i].m_FulfilledFresh : 0f, flag2 ? nativeArray2[i].m_FulfilledSewage : 0f);
                    float7 /= 128f;
                    float6 += float7;
                    float value = math.csum(float7 * float5) / dynamicBuffer.Length;
                    foreach (Renter item in dynamicBuffer)
                    {
                        if (m_Resources.TryGetBuffer(item.m_Renter, out var bufferData))
                        {
                            int num = MathUtils.RoundToIntRandom(ref random, value);
                            EconomyUtils.AddResources(Resource.Money, -num, bufferData);
                        }
                    }
                }
                float3 float8 = float6 * float5;
                EnqueueFeeEvent(PlayerResource.Electricity, float6.x, float8.x);
                EnqueueFeeEvent(PlayerResource.Water, float6.y, float8.y);
                EnqueueFeeEvent(PlayerResource.Sewage, float6.z, float8.z);
            }

            private void EnqueueFeeEvent(PlayerResource resource, float totalSold, float totalIncome)
            {
                m_FeeQueue.Enqueue(new ServiceFeeSystem.FeeEvent
                {
                    m_Resource = resource,
                    m_Amount = totalSold,
                    m_Cost = totalIncome,
                    m_Outside = false
                });
            }

            void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
            }
        }

        [BurstCompile]
        private struct ChargeGarbageFeeJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public BufferTypeHandle<Renter> m_RenterType;

            [ReadOnly]
            public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

            [ReadOnly]
            public ComponentTypeHandle<CurrentDistrict> m_CurrentDistrictType;

            [ReadOnly]
            public ComponentTypeHandle<CurrentOverlayDistrict> m_CurrentOverlayDistrictType;

            [ReadOnly]
            public BufferTypeHandle<InstalledUpgrade> m_InstalledUpgradeType;

            [ReadOnly]
            public ComponentLookup<Citizen> m_Citizens;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_Prefabs;

            [ReadOnly]
            public ComponentLookup<ConsumptionData> m_ConsumptionDatas;

            [ReadOnly]
            public ComponentLookup<SpawnableBuildingData> m_SpawnableDatas;

            [ReadOnly]
            public ComponentLookup<ZoneData> m_ZoneDatas;

            [ReadOnly]
            public ComponentLookup<HomelessHousehold> m_HomelessHousehold;

            [ReadOnly]
            public ComponentLookup<Game.Companies.StorageCompany> m_Storages;

            [ReadOnly]
            public ComponentLookup<BuildingPropertyData> m_BuildingPropertyDatas;

            [ReadOnly]
            public BufferLookup<HouseholdCitizen> m_HouseholdCitizens;

            [ReadOnly]
            public BufferLookup<Employee> m_Employees;

            [ReadOnly]
            public BufferLookup<Renter> m_Renters;

            [ReadOnly]
            public BufferLookup<Game.Buildings.Student> m_Students;

            [ReadOnly]
            public BufferLookup<Occupant> m_Occupants;

            [ReadOnly]
            public BufferLookup<Patient> m_Patients;

            [NativeDisableParallelForRestriction]
            public BufferLookup<Resources> m_Resources;

            [ReadOnly]
            public BufferLookup<DistrictModifier> m_DistrictModifiers;

            [ReadOnly]
            public BufferLookup<CityModifier> m_CityModifiers;

            [ReadOnly]
            public BufferLookup<ServiceFee> m_Fees;

            public OverlayDistrictContext m_OverlayDistrictContext;

            [ReadOnly]
            public Entity m_City;

            [ReadOnly]
            public uint m_UpdateFrameIndex;

            [ReadOnly]
            public RandomSeed m_RandomSeed;

            [ReadOnly]
            public GarbageParameterData m_GarbageParameters;

            [ReadOnly]
            public EconomyParameterData m_EconomyParameters;

            public NativeQueue<ServiceFeeSystem.FeeEvent>.ParallelWriter m_FeeQueue;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                if (chunk.GetSharedComponent(m_UpdateFrameType).m_Index != m_UpdateFrameIndex)
                {
                    return;
                }
                NativeArray<Entity> nativeArray = chunk.GetNativeArray(m_EntityType);
                BufferAccessor<Renter> bufferAccessor = chunk.GetBufferAccessor(ref m_RenterType);
                NativeArray<CurrentDistrict> nativeArray2 = chunk.GetNativeArray(ref m_CurrentDistrictType);
                NativeArray<CurrentOverlayDistrict> nativeArray3 = chunk.GetNativeArray(ref m_CurrentOverlayDistrictType);
                BufferAccessor<InstalledUpgrade> bufferAccessor2 = chunk.GetBufferAccessor(ref m_InstalledUpgradeType);
                DynamicBuffer<CityModifier> cityModifiers = m_CityModifiers[m_City];
                float fee = ServiceFeeSystem.GetFee(PlayerResource.Garbage, m_Fees[m_City]);
                float num = 0f;
                float num2 = 0f;
                Random random = m_RandomSeed.GetRandom(unfilteredChunkIndex);
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity entity = nativeArray[i];
                    DynamicBuffer<Renter> dynamicBuffer = bufferAccessor[i];
                    if (dynamicBuffer.Length == 0)
                    {
                        continue;
                    }
                    Entity prefab = m_Prefabs[entity].m_Prefab;
                    m_ConsumptionDatas.TryGetComponent(prefab, out var componentData);
                    if (bufferAccessor2.Length != 0)
                    {
                        UpgradeUtils.CombineStats(ref componentData, bufferAccessor2[i], ref m_Prefabs, ref m_ConsumptionDatas);
                    }
                    CurrentDistrict currentDistrict = nativeArray2.Length > 0 ? nativeArray2[i] : default;
                    CurrentOverlayDistrict currentOverlayDistrict = nativeArray3.Length > 0 ? nativeArray3[i] : default;
                    GarbageAccumulationSystem.GetGarbageAccumulation(entity, prefab, ref componentData, currentDistrict, currentOverlayDistrict, cityModifiers, m_Citizens, m_SpawnableDatas, m_ZoneDatas, m_HomelessHousehold, m_HouseholdCitizens, m_Renters, m_Employees, m_Students, m_Occupants, m_Patients, m_DistrictModifiers, ref m_GarbageParameters, in m_OverlayDistrictContext);
                    float num3 = componentData.m_GarbageAccumulation / 128f;
                    if (num3 <= 0f)
                    {
                        continue;
                    }
                    float num4 = num3 * fee;
                    num += num3;
                    num2 += num4;
                    bool flag = m_BuildingPropertyDatas.TryGetComponent(prefab, out var componentData2) && PropertyUtils.IsMixedBuilding(componentData2);
                    float num5 = 0f;
                    float num6 = 0f;
                    int num7 = 0;
                    if (flag)
                    {
                        num5 = num4 * m_EconomyParameters.m_MixedBuildingCompanyRentPercentage;
                        num6 = num4 - num5;
                        for (int j = 0; j < dynamicBuffer.Length; j++)
                        {
                            if (m_HouseholdCitizens.HasBuffer(dynamicBuffer[j].m_Renter))
                            {
                                num7++;
                            }
                        }
                    }
                    for (int k = 0; k < dynamicBuffer.Length; k++)
                    {
                        Entity renter = dynamicBuffer[k].m_Renter;
                        if (!m_Storages.HasComponent(renter) && m_Resources.TryGetBuffer(renter, out var bufferData))
                        {
                            float value;
                            if (flag)
                            {
                                if (m_HouseholdCitizens.HasBuffer(renter))
                                {
                                    value = num7 > 0 ? num6 / num7 : 0f;
                                }
                                else
                                {
                                    value = num5;
                                }
                            }
                            else
                            {
                                value = num4 / dynamicBuffer.Length;
                            }
                            int num8 = MathUtils.RoundToIntRandom(ref random, value);
                            EconomyUtils.AddResources(Resource.Money, -num8, bufferData);
                        }
                    }
                }
                if (num > 0f)
                {
                    m_FeeQueue.Enqueue(new ServiceFeeSystem.FeeEvent
                    {
                        m_Resource = PlayerResource.Garbage,
                        m_Amount = num,
                        m_Cost = num2,
                        m_Outside = false
                    });
                }
            }

            void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
            }
        }

        private const int kUpdatesPerDay = 128;

        private SimulationSystem m_SimulationSystem;

        private CitySystem m_CitySystem;

        private ServiceFeeSystem m_ServiceFeeSystem;

        private EntityQuery m_ConsumerGroup;

        private EntityQuery m_GarbageProducerGroup;

        private EntityQuery m_GarbageFacilityQuery;

        public override int GetUpdateInterval(SystemUpdatePhase phase)
        {
            return 128;
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_ServiceFeeSystem = World.GetOrCreateSystemManaged<ServiceFeeSystem>();

            m_ConsumerGroup = SystemAPI.QueryBuilder()
                .WithAll<Building, Renter, UpdateFrame>()
                .WithAny<ElectricityConsumer, WaterConsumer>()
                .WithNone<Deleted, Temp>()
                .Build();

            m_GarbageProducerGroup = SystemAPI.QueryBuilder()
                .WithAll<Building, Renter, GarbageProducer, PrefabRef, UpdateFrame>()
                .WithNone<Deleted, Destroyed, Temp>()
                .Build();

            RequireForUpdate<EconomyParameterData>();

            m_GarbageFacilityQuery = SystemAPI.QueryBuilder()
                .WithAll<Game.Buildings.GarbageFacility>()
                .WithNone<Game.Objects.OutsideConnection, Deleted, Destroyed, Temp>()
                .Build();
        }

        protected override void OnUpdate()
        {
            uint updateFrame = SimulationUtils.GetUpdateFrame(m_SimulationSystem.frameIndex, 128, 16);
            NativeQueue<ServiceFeeSystem.FeeEvent>.ParallelWriter feeQueue = m_ServiceFeeSystem.GetFeeQueue(out var deps).AsParallelWriter();
            SellUtilitiesJob jobData = new SellUtilitiesJob
            {
                m_RenterType = SystemAPI.GetBufferTypeHandle<Renter>(true),
                m_ElectricityConsumerType = SystemAPI.GetComponentTypeHandle<ElectricityConsumer>(true),
                m_WaterConsumerType = SystemAPI.GetComponentTypeHandle<WaterConsumer>(true),
                m_UpdateFrameType = SystemAPI.GetSharedComponentTypeHandle<UpdateFrame>(),
                m_Resources = SystemAPI.GetBufferLookup<Resources>(false),
                m_Fees = SystemAPI.GetBufferLookup<ServiceFee>(true),
                m_City = m_CitySystem.City,
                m_UpdateFrameIndex = updateFrame,
                m_FeeQueue = feeQueue,
                m_RandomSeed = RandomSeed.Next()
            };
            Dependency = jobData.ScheduleParallel(m_ConsumerGroup, JobHandle.CombineDependencies(Dependency, deps));
            if (
                SystemAPI.TryGetSingleton<GarbageParameterData>(out var garbageParameters) &&
                SystemAPI.TryGetSingleton<EconomyParameterData>(out var economyParameters) &&
                !EntityManager.HasEnabledComponent<Locked>(garbageParameters.m_GarbageServicePrefab)
            )
            {
                bool flag = false;
                NativeArray<Entity> nativeArray = m_GarbageFacilityQuery.ToEntityArray(Allocator.TempJob);
                for (int i = 0; i < nativeArray.Length; i++)
                {
                    if (EntityManager.TryGetComponent<Building>(nativeArray[i], out var component) && !BuildingUtils.CheckOption(component, BuildingOption.Inactive))
                    {
                        flag = true;
                        break;
                    }
                }
                nativeArray.Dispose();
                if (flag)
                {
                    ChargeGarbageFeeJob jobData2 = new ChargeGarbageFeeJob
                    {
                        m_EntityType = SystemAPI.GetEntityTypeHandle(),
                        m_RenterType = SystemAPI.GetBufferTypeHandle<Renter>(true),
                        m_UpdateFrameType = SystemAPI.GetSharedComponentTypeHandle<UpdateFrame>(),
                        m_CurrentDistrictType = SystemAPI.GetComponentTypeHandle<CurrentDistrict>(true),
                        m_CurrentOverlayDistrictType = SystemAPI.GetComponentTypeHandle<CurrentOverlayDistrict>(true),
                        m_InstalledUpgradeType = SystemAPI.GetBufferTypeHandle<InstalledUpgrade>(true),
                        m_Citizens = SystemAPI.GetComponentLookup<Citizen>(true),
                        m_Prefabs = SystemAPI.GetComponentLookup<PrefabRef>(true),
                        m_ConsumptionDatas = SystemAPI.GetComponentLookup<ConsumptionData>(true),
                        m_SpawnableDatas = SystemAPI.GetComponentLookup<SpawnableBuildingData>(true),
                        m_ZoneDatas = SystemAPI.GetComponentLookup<ZoneData>(true),
                        m_HomelessHousehold = SystemAPI.GetComponentLookup<HomelessHousehold>(true),
                        m_Storages = SystemAPI.GetComponentLookup<Game.Companies.StorageCompany>(true),
                        m_BuildingPropertyDatas = SystemAPI.GetComponentLookup<BuildingPropertyData>(true),
                        m_HouseholdCitizens = SystemAPI.GetBufferLookup<HouseholdCitizen>(true),
                        m_Employees = SystemAPI.GetBufferLookup<Employee>(true),
                        m_Renters = SystemAPI.GetBufferLookup<Renter>(true),
                        m_Students = SystemAPI.GetBufferLookup<Game.Buildings.Student>(true),
                        m_Occupants = SystemAPI.GetBufferLookup<Occupant>(true),
                        m_Patients = SystemAPI.GetBufferLookup<Patient>(true),
                        m_Resources = SystemAPI.GetBufferLookup<Resources>(false),
                        m_DistrictModifiers = SystemAPI.GetBufferLookup<DistrictModifier>(true),
                        m_CityModifiers = SystemAPI.GetBufferLookup<CityModifier>(true),
                        m_Fees = SystemAPI.GetBufferLookup<ServiceFee>(true),
                        m_OverlayDistrictContext = OverlayDistrictContext.Create(this),
                        m_City = m_CitySystem.City,
                        m_UpdateFrameIndex = updateFrame,
                        m_RandomSeed = RandomSeed.Next(),
                        m_GarbageParameters = garbageParameters,
                        m_EconomyParameters = economyParameters,
                        m_FeeQueue = feeQueue
                    };
                    Dependency = jobData2.ScheduleParallel(m_GarbageProducerGroup, Dependency);
                }
            }
            m_ServiceFeeSystem.AddQueueWriter(Dependency);
        }
    }
}