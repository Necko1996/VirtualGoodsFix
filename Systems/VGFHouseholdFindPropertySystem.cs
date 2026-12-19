using Colossal;
using Colossal.Collections;
using Colossal.Entities;
using Game;
using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Debug;
using Game.Economy;
using Game.Net;
using Game.Objects;
using Game.Pathfind;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using Game.Zones;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace VirtualGoodsFix.Systems
{
    public partial class VGFHouseholdFindPropertySystem : GameSystemBase
    {
        public struct CachedPropertyInformation
        {
            public int free;
        }

        public struct GenericApartmentQuality
        {
            public float apartmentSize;

            public float2 educationBonus;

            public float welfareBonus;

            public float score;

            public int level;
        }

        [BurstCompile]
        private struct PreparePropertyJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public ComponentLookup<BuildingPropertyData> m_BuildingProperties;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_Prefabs;

            [ReadOnly]
            public BufferLookup<Renter> m_Renters;

            [ReadOnly]
            public ComponentLookup<Abandoned> m_Abandoneds;

            [ReadOnly]
            public ComponentLookup<Game.Buildings.Park> m_Parks;

            [ReadOnly]
            public ComponentLookup<BuildingData> m_BuildingDatas;

            [ReadOnly]
            public ComponentLookup<ParkData> m_ParkDatas;

            [ReadOnly]
            public ComponentLookup<Household> m_Households;

            public NativeParallelHashMap<Entity, CachedPropertyInformation>.ParallelWriter m_PropertyData;

            private int CalculateFree(Entity property)
            {
                if (!m_Prefabs.TryGetComponent(property, out var prefabRef))
                {
                    return 0;
                }

                Entity prefab = prefabRef.m_Prefab;
                int num = 0;
                if (m_BuildingDatas.HasComponent(prefab) && (m_Abandoneds.HasComponent(property) || (m_Parks.HasComponent(property) && m_ParkDatas.TryGetComponent(prefab, out var parkData) && parkData.m_AllowHomeless)))
                {
                    num = BuildingUtils.GetShelterHomelessCapacity(prefab, ref m_BuildingDatas, ref m_BuildingProperties) - m_Renters[property].Length;
                }
                else if (m_BuildingProperties.TryGetComponent(prefab, out var buildingPropertyData))
                {
                    DynamicBuffer<Renter> dynamicBuffer = m_Renters[property];
                    num = buildingPropertyData.CountProperties(AreaType.Residential);
                    for (int i = 0; i < dynamicBuffer.Length; i++)
                    {
                        if (m_Households.HasComponent(dynamicBuffer[i].m_Renter))
                        {
                            num--;
                        }
                    }
                }
                return num;
            }

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> nativeArray = chunk.GetNativeArray(m_EntityType);
                for (int i = 0; i < nativeArray.Length; i++)
                {
                    Entity entity = nativeArray[i];
                    int num = CalculateFree(entity);
                    if (num > 0)
                    {
                        m_PropertyData.TryAdd(entity, new CachedPropertyInformation
                        {
                            free = num
                        });
                    }
                }
            }

            void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
            }
        }

        [BurstCompile]
        private struct FindPropertyJob : IJob
        {
            [ReadOnly]
            public NativeList<Entity> m_HomelessHouseholdChunks;

            [ReadOnly]
            public NativeList<Entity> m_MovedInHouseholdChunks;

            [ReadOnly]
            public NativeList<Entity> m_UnHousedHouseholdChunks;

            //public int m_NormalChunkStartIndex;

            public NativeParallelHashMap<Entity, CachedPropertyInformation> m_CachedPropertyInfo;

            [ReadOnly]
            public ComponentLookup<BuildingData> m_BuildingDatas;

            [ReadOnly]
            public ComponentLookup<PropertyOnMarket> m_PropertiesOnMarket;

            [ReadOnly]
            public BufferLookup<PathInformations> m_PathInformationBuffers;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_PrefabRefs;

            [ReadOnly]
            public ComponentLookup<Building> m_Buildings;

            [ReadOnly]
            public ComponentLookup<Worker> m_Workers;

            [ReadOnly]
            public ComponentLookup<Game.Citizens.Student> m_Students;

            [ReadOnly]
            public ComponentLookup<BuildingPropertyData> m_BuildingProperties;

            [ReadOnly]
            public ComponentLookup<SpawnableBuildingData> m_SpawnableDatas;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            [ReadOnly]
            public BufferLookup<ResourceAvailability> m_Availabilities;

            [ReadOnly]
            public BufferLookup<Game.Net.ServiceCoverage> m_ServiceCoverages;

            [ReadOnly]
            public ComponentLookup<HomelessHousehold> m_HomelessHouseholds;

            [ReadOnly]
            public ComponentLookup<Citizen> m_Citizens;

            [ReadOnly]
            public ComponentLookup<CrimeProducer> m_Crimes;

            [ReadOnly]
            public ComponentLookup<Transform> m_Transforms;

            [ReadOnly]
            public ComponentLookup<Locked> m_Lockeds;

            [ReadOnly]
            public BufferLookup<CityModifier> m_CityModifiers;

            [ReadOnly]
            public ComponentLookup<HealthProblem> m_HealthProblems;

            [ReadOnly]
            public ComponentLookup<Game.Buildings.Park> m_Parks;

            [ReadOnly]
            public ComponentLookup<Abandoned> m_Abandoneds;

            [ReadOnly]
            public BufferLookup<OwnedVehicle> m_OwnedVehicles;

            [ReadOnly]
            public ComponentLookup<ElectricityConsumer> m_ElectricityConsumers;

            [ReadOnly]
            public ComponentLookup<WaterConsumer> m_WaterConsumers;

            [ReadOnly]
            public ComponentLookup<GarbageProducer> m_GarbageProducers;

            [ReadOnly]
            public ComponentLookup<MailProducer> m_MailProducers;

            [ReadOnly]
            public ComponentLookup<Household> m_Households;

            [ReadOnly]
            public ComponentLookup<CurrentBuilding> m_CurrentBuildings;

            [ReadOnly]
            public ComponentLookup<CurrentTransport> m_CurrentTransports;

            [ReadOnly]
            public ComponentLookup<PathInformation> m_PathInformations;

            [ReadOnly]
            public BufferLookup<HouseholdCitizen> m_CitizenBuffers;

            [ReadOnly]
            public BufferLookup<Resources> m_Resources;

            public ComponentLookup<PropertySeeker> m_PropertySeekers;

            [ReadOnly]
            public NativeArray<AirPollution> m_AirPollutionMap;

            [ReadOnly]
            public NativeArray<GroundPollution> m_PollutionMap;

            [ReadOnly]
            public NativeArray<NoisePollution> m_NoiseMap;

            [ReadOnly]
            public CellMapData<TelecomCoverage> m_TelecomCoverages;

            [ReadOnly]
            public NativeArray<int> m_TaxRates;

            [ReadOnly]
            public CountResidentialPropertySystem.ResidentialPropertyData m_ResidentialPropertyData;

            [ReadOnly]
            public HealthcareParameterData m_HealthcareParameters;

            [ReadOnly]
            public ParkParameterData m_ParkParameters;

            [ReadOnly]
            public EducationParameterData m_EducationParameters;

            [ReadOnly]
            public TelecomParameterData m_TelecomParameters;

            [ReadOnly]
            public GarbageParameterData m_GarbageParameters;

            [ReadOnly]
            public PoliceConfigurationData m_PoliceParameters;

            [ReadOnly]
            public CitizenHappinessParameterData m_CitizenHappinessParameterData;

            [ReadOnly]
            public EconomyParameterData m_EconomyParameters;

            [ReadOnly]
            public TripPriorityParametersData m_TripPriorityParameters;

            [ReadOnly]
            public uint m_SimulationFrame;

            public EntityCommandBuffer m_CommandBuffer;

            [ReadOnly]
            public Entity m_City;

            public NativeQueue<SetupQueueItem>.ParallelWriter m_PathfindQueue;

            public NativeQueue<RentAction>.ParallelWriter m_RentActionQueue;

            public NativeCounter.Concurrent m_DebugStartFindHomeHomelessCounter;

            public NativeCounter.Concurrent m_DebugStartFindHomeNormalCounter;

            public NativeCounter.Concurrent m_DebugRetryInvalidTargetCounter;

            public NativeCounter.Concurrent m_DebugMoveAwayNoPropertyCounter;

            public NativeCounter.Concurrent m_DebugKeptOldHomeCounter;

            public NativeCounter.Concurrent m_DebugRentedNewPropertyCounter;

            private void StartHomeFinding(Entity household, Entity commuteCitizen, Entity targetLocation, Entity oldHome, float minimumScore, bool targetIsOrigin, DynamicBuffer<HouseholdCitizen> citizens)
            {
                m_CommandBuffer.AddComponent(household, new PathInformation
                {
                    m_State = PathFlags.Pending
                });
                Household household2 = m_Households[household];
                PathfindWeights weights = default;
                if (m_Citizens.TryGetComponent(commuteCitizen, out var componentData))
                {
                    weights = CitizenUtils.GetPathfindWeights(componentData, household2, citizens.Length);
                }
                else
                {
                    weights.m_Value = CitizenUtils.GetPathfindWeights(componentData, household2, citizens.Length).m_Value;
                }

                PathfindParameters parameters = new PathfindParameters
                {
                    m_MaxSpeed = 111.111115f,
                    m_WalkSpeed = 1.6666667f,
                    m_Weights = weights,
                    m_Methods = (PathMethod.Pedestrian | PathMethod.PublicTransportDay),
                    m_MaxCost = m_TripPriorityParameters.GetMaxCost(m_TripPriorityParameters.m_PriorityGoingHome),
                    m_PathfindFlags = (PathfindFlags.Simplified | PathfindFlags.IgnorePath)
                };
                SetupQueueTarget a = new SetupQueueTarget
                {
                    m_Type = SetupTargetType.CurrentLocation,
                    m_Methods = PathMethod.Pedestrian,
                    m_Entity = targetLocation
                };
                SetupQueueTarget b = new SetupQueueTarget
                {
                    m_Type = SetupTargetType.FindHome,
                    m_Methods = PathMethod.Pedestrian,
                    m_Entity = household,
                    m_Entity2 = oldHome,
                    m_Value2 = minimumScore
                };
                if (m_OwnedVehicles.TryGetBuffer(household, out var bufferData) && bufferData.Length != 0)
                {
                    parameters.m_Methods |= (PathMethod)(targetIsOrigin ? 8194 : 8198);
                    parameters.m_ParkingSize = float.MinValue;
                    parameters.m_IgnoredRules |= RuleFlags.ForbidCombustionEngines | RuleFlags.ForbidHeavyTraffic | RuleFlags.ForbidSlowTraffic | RuleFlags.AvoidBicycles;
                    a.m_Methods |= PathMethod.Road | PathMethod.MediumRoad;
                    a.m_RoadTypes |= RoadTypes.Car;
                    b.m_Methods |= PathMethod.Road | PathMethod.MediumRoad;
                    b.m_RoadTypes |= RoadTypes.Car;
                }
                if (targetIsOrigin)
                {
                    parameters.m_MaxSpeed.y = 277.77777f;
                    parameters.m_Methods |= PathMethod.Taxi | PathMethod.PublicTransportNight;
                    parameters.m_TaxiIgnoredRules = VehicleUtils.GetIgnoredPathfindRulesTaxiDefaults();
                }
                else
                {
                    CommonUtils.Swap(ref a, ref b);
                }
                parameters.m_MaxResultCount = 10;
                parameters.m_PathfindFlags |= (PathfindFlags)(targetIsOrigin ? 256 : 128);
                m_CommandBuffer.AddBuffer<PathInformations>(household).Add(new PathInformations
                {
                    m_State = PathFlags.Pending
                });
                SetupQueueItem value = new SetupQueueItem(household, parameters, a, b);
                m_PathfindQueue.Enqueue(value);
            }

            private Entity GetFirstWorkplaceOrSchool(DynamicBuffer<HouseholdCitizen> citizens, ref Entity citizen)
            {
                for (int i = 0; i < citizens.Length; i++)
                {
                    citizen = citizens[i].m_Citizen;
                    if (m_Workers.TryGetComponent(citizen, out var worker))
                    {
                        return worker.m_Workplace;
                    }
                    if (m_Students.TryGetComponent(citizen, out var student))
                    {
                        return student.m_School;
                    }
                }
                return Entity.Null;
            }

            private Entity GetCurrentLocation(DynamicBuffer<HouseholdCitizen> citizens)
            {
                for (int i = 0; i < citizens.Length; i++)
                {
                    if (m_CurrentBuildings.TryGetComponent(citizens[i].m_Citizen, out var componentData))
                    {
                        return componentData.m_CurrentBuilding;
                    }
                    if (m_CurrentTransports.TryGetComponent(citizens[i].m_Citizen, out var componentData2))
                    {
                        return componentData2.m_CurrentTransport;
                    }
                }
                return Entity.Null;
            }

            public void Execute()
            {
                DynamicBuffer<CityModifier> cityModifiers = m_CityModifiers[m_City];

                int num = 0;
                for (int j = 0; j < m_MovedInHouseholdChunks.Length; j++)
                {
                    Entity householdEntity2 = m_MovedInHouseholdChunks[j];
                    if (ProcessFindHome(householdEntity2, cityModifiers))
                    {
                        num++;
                    }
                    if (num >= kMaxProcessNormalHouseholdPerUpdate)
                    {
                        break;
                    }
                }
                
                num = 0;
                for (int i = 0; i < m_HomelessHouseholdChunks.Length; i++)
                {
                    Entity householdEntity = m_HomelessHouseholdChunks[i];
                    if (ProcessFindHome(householdEntity, cityModifiers))
                    {
                        num++;
                    }
                    if (num >= kMaxProcessHomelessHouseholdPerUpdate)
                    {
                        break;
                    }
                }

                num = 0;
                for (int i = 0; i < m_UnHousedHouseholdChunks.Length; i++)
                {
                    Entity householdEntity = m_UnHousedHouseholdChunks[i];
                    if (ProcessFindHome(householdEntity, cityModifiers))
                    {
                        num++;
                    }
                    if (num >= kMaxProcessUnhousedHouseholdPerUpdate)
                    {
                        break;
                    }
                }

                //int num = 0;
                //int normalChunkCount = m_MovedInHouseholdChunks.Length;
                //if (normalChunkCount > 0)
                //{
                //    int startChunk = (m_NormalChunkStartIndex & int.MaxValue) % normalChunkCount;
                //    for (int offset = 0; offset < normalChunkCount && num < kMaxProcessNormalHouseholdPerUpdate; offset++)
                //    {
                //        int c = (startChunk + offset) % normalChunkCount;
                //        if (ProcessFindHome(m_MovedInHouseholdChunks[c], cityModifiers))
                //        {
                //            num++;
                //        }
                //    }
                //}

                //num = 0;
                //normalChunkCount = m_HomelessHouseholdChunks.Length;
                //if (normalChunkCount > 0)
                //{
                //    int startChunk = (m_NormalChunkStartIndex & int.MaxValue) % normalChunkCount;
                //    for (int c = 0; c < normalChunkCount && num < kMaxProcessHomelessHouseholdPerUpdate; c++)
                //    {
                //        int a = (startChunk + c) % normalChunkCount;
                //        if (ProcessFindHome(m_HomelessHouseholdChunks[a], cityModifiers))
                //        {
                //            num++;
                //        }
                //    }
                //}

                //num = 0;
                //normalChunkCount = m_UnHousedHouseholdChunks.Length;
                //if (normalChunkCount > 0)
                //{
                //    int startChunk = (m_NormalChunkStartIndex & int.MaxValue) % normalChunkCount;
                //    for (int offset = 0; offset < normalChunkCount && num < kMaxProcessUnhousedHouseholdPerUpdate; offset++)
                //    {
                //        int c = (startChunk + offset) % normalChunkCount;
                //        if (ProcessFindHome(m_UnHousedHouseholdChunks[c], cityModifiers))
                //        {
                //            num++;
                //        }
                //    }
                //}
            }

            private bool ProcessFindHome(Entity householdEntity, DynamicBuffer<CityModifier> cityModifiers)
            {
                DynamicBuffer<HouseholdCitizen> dynamicBuffer = m_CitizenBuffers[householdEntity];
                if (dynamicBuffer.Length == 0)
                {
                    return false;
                }
                PropertySeeker propertySeeker = m_PropertySeekers[householdEntity];
                if (m_PathInformationBuffers.TryGetBuffer(householdEntity, out var bufferData))
                {
                    ProcessPathInformations(householdEntity, bufferData, propertySeeker, dynamicBuffer, cityModifiers);
                    return false;
                }
                Entity householdHomeBuilding = BuildingUtils.GetHouseholdHomeBuilding(householdEntity, ref m_PropertyRenters, ref m_HomelessHouseholds);
                //uint cooldown = (householdHomeBuilding == Entity.Null) ? (uint)kFindPropertyCoolDown : (uint)kRetryCoolDown;
                uint cooldown = (uint)kFindPropertyCoolDown;
                if (propertySeeker.m_LastPropertySeekFrame > 0 && propertySeeker.m_LastPropertySeekFrame + cooldown > m_SimulationFrame)
                {
                    if (householdHomeBuilding == Entity.Null
                        && math.csum(m_ResidentialPropertyData.m_FreeProperties) <= 0
                        && (!m_PathInformations.TryGetComponent(householdEntity, out var pathInfo) || pathInfo.m_State != PathFlags.Pending)) 
                    {
                        m_DebugMoveAwayNoPropertyCounter.Increment();
                        CitizenUtils.HouseholdMoveAway(m_CommandBuffer, householdEntity);
                    }
                    return false;
                }

                Entity citizen = Entity.Null;
                Entity firstWorkplaceOrSchool = GetFirstWorkplaceOrSchool(dynamicBuffer, ref citizen);
                bool flag = firstWorkplaceOrSchool == Entity.Null;
                Entity entity = (flag ? GetCurrentLocation(dynamicBuffer) : firstWorkplaceOrSchool);
                if (entity == Entity.Null)
                {
                    if (householdHomeBuilding == Entity.Null && propertySeeker.m_LastPropertySeekFrame > 0)
                    {
                        m_DebugMoveAwayNoPropertyCounter.Increment();
                        CitizenUtils.HouseholdMoveAway(m_CommandBuffer, householdEntity);
                    }
                    return false;
                }

                bool isHomeless = m_HomelessHouseholds.HasComponent(householdEntity);

                if (isHomeless && householdHomeBuilding != Entity.Null && math.csum(m_ResidentialPropertyData.m_FreeProperties) <= 0)
                {
                    propertySeeker.m_LastPropertySeekFrame = math.max(1u, m_SimulationFrame);
                    m_PropertySeekers[householdEntity] = propertySeeker;
                    return false;
                }

                bool canAffordCurrentHome = false;
                if (!isHomeless && householdHomeBuilding != Entity.Null && !m_Abandoneds.HasComponent(householdHomeBuilding))
                {
                    if (m_PropertyRenters.TryGetComponent(householdEntity, out var currentRenter))
                    {
                        bool needSupport = CitizenUtils.IsHouseholdNeedSupport(dynamicBuffer, ref m_Citizens, ref m_Students);
                        int income = EconomyUtils.GetHouseholdIncome(dynamicBuffer, ref m_Workers, ref m_Citizens, ref m_HealthProblems, ref m_EconomyParameters, m_TaxRates);
                        canAffordCurrentHome = needSupport || income >= currentRenter.m_Rent;
                    }
                }

                float bestPropertyScore = (householdHomeBuilding == Entity.Null)
                    ? float.NegativeInfinity
                    : (isHomeless
                        ? float.NegativeInfinity
                        : PropertyUtils.GetPropertyScore(householdHomeBuilding, householdEntity, dynamicBuffer, ref m_PrefabRefs, ref m_BuildingProperties, ref m_Buildings, ref m_BuildingDatas, ref m_Households, ref m_Citizens, ref m_Students, ref m_Workers, ref m_SpawnableDatas, ref m_Crimes, ref m_ServiceCoverages, ref m_Lockeds, ref m_ElectricityConsumers, ref m_WaterConsumers, ref m_GarbageProducers, ref m_MailProducers, ref m_Transforms, ref m_Abandoneds, ref m_Parks, ref m_Availabilities, m_TaxRates, m_PollutionMap, m_AirPollutionMap, m_NoiseMap, m_TelecomCoverages, cityModifiers, m_HealthcareParameters.m_HealthcareServicePrefab, m_ParkParameters.m_ParkServicePrefab, m_EducationParameters.m_EducationServicePrefab, m_TelecomParameters.m_TelecomServicePrefab, m_GarbageParameters.m_GarbageServicePrefab, m_PoliceParameters.m_PoliceServicePrefab, m_CitizenHappinessParameterData, m_GarbageParameters));

                float minimumScore = bestPropertyScore;
                if (canAffordCurrentHome)
                {
                    minimumScore = bestPropertyScore > 0f
                        ? bestPropertyScore * kKeepCurrentHomeMultiplier
                        : bestPropertyScore + 50f;
                }

                propertySeeker.m_TargetProperty = firstWorkplaceOrSchool;
                propertySeeker.m_BestProperty = householdHomeBuilding;
                propertySeeker.m_BestPropertyScore = minimumScore;
                propertySeeker.m_LastPropertySeekFrame = math.max(1u, m_SimulationFrame);
                m_PropertySeekers[householdEntity] = propertySeeker;
                if (isHomeless)
                {
                    m_DebugStartFindHomeHomelessCounter.Increment();
                }
                else
                {
                    m_DebugStartFindHomeNormalCounter.Increment();
                }
                StartHomeFinding(householdEntity, citizen, entity, householdHomeBuilding, minimumScore, flag, dynamicBuffer);
                return true;
            }

            private void ProcessPathInformations(Entity householdEntity, DynamicBuffer<PathInformations> pathInformations, PropertySeeker propertySeeker, DynamicBuffer<HouseholdCitizen> citizens, DynamicBuffer<CityModifier> cityModifiers)
            {
                int num = 0;
                PathInformations pathInformations2 = pathInformations[num];
                if ((pathInformations2.m_State & PathFlags.Pending) != 0)
                {
                    return;
                }
                m_CommandBuffer.RemoveComponent<PathInformations>(householdEntity);
                bool flag = propertySeeker.m_TargetProperty != Entity.Null;
                Entity entity = (flag ? pathInformations2.m_Origin : pathInformations2.m_Destination);
                bool flag2 = false;
                CachedPropertyInformation cachedInfo = default;
                while (!m_CachedPropertyInfo.TryGetValue(entity, out cachedInfo) || cachedInfo.free <= 0)
                {
                    num++;
                    if (pathInformations.Length > num)
                    {
                        pathInformations2 = pathInformations[num];
                        entity = (flag ? pathInformations2.m_Origin : pathInformations2.m_Destination);
                        continue;
                    }
                    entity = Entity.Null;
                    flag2 = true;
                    break;
                }
                Entity firstCandidate = (pathInformations.Length != 0)
                    ? (flag ? pathInformations[0].m_Origin : pathInformations[0].m_Destination)
                    : Entity.Null;

                bool isMovedIn = (m_Households[householdEntity].m_Flags & HouseholdFlags.MovedIn) != 0;

                if (flag2 && firstCandidate != Entity.Null)
                {
                    if (!isMovedIn)
                    {
                        m_DebugMoveAwayNoPropertyCounter.Increment();
                        CitizenUtils.HouseholdMoveAway(m_CommandBuffer, householdEntity);
                        return;
                    }

                    propertySeeker.m_LastPropertySeekFrame = m_SimulationFrame;
                    m_PropertySeekers[householdEntity] = propertySeeker;
                    return;
                }
                float num2 = float.NegativeInfinity;
                if (entity != Entity.Null && cachedInfo.free > 0)
                {
                    num2 = PropertyUtils.GetPropertyScore(entity, householdEntity, citizens, ref m_PrefabRefs, ref m_BuildingProperties, ref m_Buildings, ref m_BuildingDatas, ref m_Households, ref m_Citizens, ref m_Students, ref m_Workers, ref m_SpawnableDatas, ref m_Crimes, ref m_ServiceCoverages, ref m_Lockeds, ref m_ElectricityConsumers, ref m_WaterConsumers, ref m_GarbageProducers, ref m_MailProducers, ref m_Transforms, ref m_Abandoneds, ref m_Parks, ref m_Availabilities, m_TaxRates, m_PollutionMap, m_AirPollutionMap, m_NoiseMap, m_TelecomCoverages, cityModifiers, m_HealthcareParameters.m_HealthcareServicePrefab, m_ParkParameters.m_ParkServicePrefab, m_EducationParameters.m_EducationServicePrefab, m_TelecomParameters.m_TelecomServicePrefab, m_GarbageParameters.m_GarbageServicePrefab, m_PoliceParameters.m_PoliceServicePrefab, m_CitizenHappinessParameterData, m_GarbageParameters);
                }
                if (num2 < propertySeeker.m_BestPropertyScore)
                {
                    entity = propertySeeker.m_BestProperty;
                }
                bool flag3 = (m_Households[householdEntity].m_Flags & HouseholdFlags.MovedIn) != 0;
                bool flag4 = entity != Entity.Null && BuildingUtils.IsHomelessShelterBuilding(entity, ref m_Parks, ref m_Abandoneds);
                bool flag5 = CitizenUtils.IsHouseholdNeedSupport(citizens, ref m_Citizens, ref m_Students);
                int income = EconomyUtils.GetHouseholdIncome(citizens, ref m_Workers, ref m_Citizens, ref m_HealthProblems, ref m_EconomyParameters, m_TaxRates);
                int savings = m_Resources.TryGetBuffer(householdEntity, out var resources)
                        ? EconomyUtils.GetResources(Resource.Money, resources)
                        : 0;

                bool flag6 = m_PropertiesOnMarket.TryGetComponent(entity, out var marketProperty) && (!flag3 || flag5 || marketProperty.m_AskingRent <= income || savings >= marketProperty.m_AskingRent);
                bool hasRenter = m_PropertyRenters.TryGetComponent(householdEntity, out var propertyRenter);
                bool flag7 = !hasRenter || !propertyRenter.m_Property.Equals(entity);
                bool isHomeless = m_HomelessHouseholds.TryGetComponent(householdEntity, out var homelessHousehold);
                bool alreadySheltered = isHomeless && homelessHousehold.m_TempHome != Entity.Null;
                Entity householdHomeBuilding = BuildingUtils.GetHouseholdHomeBuilding(householdEntity, ref m_PropertyRenters, ref m_HomelessHouseholds);
                if (!alreadySheltered && householdHomeBuilding != Entity.Null && householdHomeBuilding == entity)
                {
                    if (!isHomeless && !flag5 && income < propertyRenter.m_Rent && savings < propertyRenter.m_Rent)
                    {
                        CitizenUtils.HouseholdMoveAway(m_CommandBuffer, householdEntity, MoveAwayReason.NoMoney);
                    }
                    else
                    {
                        m_DebugKeptOldHomeCounter.Increment();
                        m_CommandBuffer.SetComponentEnabled<PropertySeeker>(householdEntity, value: false);
                    }
                }
                else if ((flag6 && flag7) || (flag3 && flag4 && isHomeless && !alreadySheltered))
                {
                    m_RentActionQueue.Enqueue(new RentAction
                    {
                        m_Property = entity,
                        m_Renter = householdEntity
                    });
                    if (m_CachedPropertyInfo.TryGetValue(entity, out var value))
                    {
                        value.free--;
                        m_CachedPropertyInfo[entity] = value;
                    }
                    m_DebugRentedNewPropertyCounter.Increment();
                    m_CommandBuffer.SetComponentEnabled<PropertySeeker>(householdEntity, value: false);
                }
                else if (entity == Entity.Null && (!isHomeless || homelessHousehold.m_TempHome == Entity.Null))
                {
                    m_DebugMoveAwayNoPropertyCounter.Increment();
                    if (!isHomeless && hasRenter && !flag5 && income < propertyRenter.m_Rent && savings < propertyRenter.m_Rent)
                    {
                        CitizenUtils.HouseholdMoveAway(m_CommandBuffer, householdEntity, MoveAwayReason.NoMoney);
                    }
                    else
                    {
                        CitizenUtils.HouseholdMoveAway(m_CommandBuffer, householdEntity);
                    }
                }
                else
                {
                    m_DebugRetryInvalidTargetCounter.Increment();
                    propertySeeker.m_BestProperty = default;
                    propertySeeker.m_BestPropertyScore = float.NegativeInfinity;
                    propertySeeker.m_LastPropertySeekFrame = m_SimulationFrame;
                    m_PropertySeekers[householdEntity] = propertySeeker;
                }
            }
        }

        [BurstCompile]
        private struct SumDebugCountersJob : IJob
        {
            public NativeCounter m_DebugStartFindHomeHomelessCounter;

            public NativeCounter m_DebugStartFindHomeNormalCounter;

            public NativeCounter m_DebugRetryInvalidTargetCounter;

            public NativeCounter m_DebugMoveAwayNoPropertyCounter;

            public NativeCounter m_DebugKeptOldHomeCounter;

            public NativeCounter m_DebugRentedNewPropertyCounter;

            public NativeValue<int> m_DebugStartFindHomeHomeless;

            public NativeValue<int> m_DebugStartFindHomeNormal;

            public NativeValue<int> m_DebugRetryInvalidTarget;

            public NativeValue<int> m_DebugMoveAwayNoProperty;

            public NativeValue<int> m_DebugKeptOldHome;

            public NativeValue<int> m_DebugRentedNewProperty;

            public void Execute()
            {
                m_DebugStartFindHomeHomeless.value = m_DebugStartFindHomeHomelessCounter.Count;
                m_DebugStartFindHomeNormal.value = m_DebugStartFindHomeNormalCounter.Count;
                m_DebugRetryInvalidTarget.value = m_DebugRetryInvalidTargetCounter.Count;
                m_DebugMoveAwayNoProperty.value = m_DebugMoveAwayNoPropertyCounter.Count;
                m_DebugKeptOldHome.value = m_DebugKeptOldHomeCounter.Count;
                m_DebugRentedNewProperty.value = m_DebugRentedNewPropertyCounter.Count;
            }
        }

        public bool debugDisableHomeless;

        private const int UPDATE_INTERVAL = 16;

        public static readonly int kMaxProcessUnhousedHouseholdPerUpdate = 64;

        public static readonly int kMaxProcessNormalHouseholdPerUpdate = 128;

        public static readonly int kMaxProcessHomelessHouseholdPerUpdate = 128;

        public static readonly int kFindPropertyCoolDown = 5000;

        public static readonly int kRetryCoolDown = 2000;

        public static readonly float kKeepCurrentHomeMultiplier = 1.12f;

        public static readonly float kHomelessApartmentSize = 0.01f;

        [DebugWatchValue]
        private DebugWatchDistribution m_DefaultDistribution;

        [DebugWatchValue]
        private DebugWatchDistribution m_EvaluateDistributionLow;

        [DebugWatchValue]
        private DebugWatchDistribution m_EvaluateDistributionMedium;

        [DebugWatchValue]
        private DebugWatchDistribution m_EvaluateDistributionHigh;

        [DebugWatchValue]
        private DebugWatchDistribution m_EvaluateDistributionLowrent;

        [DebugWatchValue]
        private NativeValue<int> m_DebugStartFindHomeHomeless;

        [DebugWatchValue]
        private NativeValue<int> m_DebugStartFindHomeNormal;

        [DebugWatchValue]
        private NativeValue<int> m_DebugRetryInvalidTarget;

        [DebugWatchValue]
        private NativeValue<int> m_DebugMoveAwayNoProperty;

        [DebugWatchValue]
        private NativeValue<int> m_DebugKeptOldHome;

        [DebugWatchValue]
        private NativeValue<int> m_DebugRentedNewProperty;

        private NativeCounter m_DebugStartFindHomeHomelessCounter;

        private NativeCounter m_DebugStartFindHomeNormalCounter;

        private NativeCounter m_DebugRetryInvalidTargetCounter;

        private NativeCounter m_DebugMoveAwayNoPropertyCounter;

        private NativeCounter m_DebugKeptOldHomeCounter;

        private NativeCounter m_DebugRentedNewPropertyCounter;

        private EntityQuery m_UnhousedHouseholdQuery;

        private EntityQuery m_HouseholdQuery;

        private EntityQuery m_HomelessHouseholdQuery;

        private EntityQuery m_FreePropertyQuery;

        private EntityQuery m_EconomyParameterQuery;

        private EntityQuery m_DemandParameterQuery;

        private EntityQuery m_TripPriorityParametersQuery;

        //private int m_NormalChunkStartIndex;

        private EndFrameBarrier m_EndFrameBarrier;

        private PathfindSetupSystem m_PathfindSetupSystem;

        private TaxSystem m_TaxSystem;

        private GroundPollutionSystem m_GroundPollutionSystem;

        private AirPollutionSystem m_AirPollutionSystem;

        private NoisePollutionSystem m_NoisePollutionSystem;

        private TelecomCoverageSystem m_TelecomCoverageSystem;

        private CitySystem m_CitySystem;

        private SimulationSystem m_SimulationSystem;

        private PropertyProcessingSystem m_PropertyProcessingSystem;

        private CountResidentialPropertySystem m_CountResidentialPropertySystem;

        private EntityQuery m_HealthcareParameterQuery;

        private EntityQuery m_ParkParameterQuery;

        private EntityQuery m_EducationParameterQuery;

        private EntityQuery m_TelecomParameterQuery;

        private EntityQuery m_GarbageParameterQuery;

        private EntityQuery m_PoliceParameterQuery;

        private EntityQuery m_CitizenHappinessParameterQuery;

        public override int GetUpdateInterval(SystemUpdatePhase phase)
        {
            return UPDATE_INTERVAL;
        }

        protected override void OnCreate()
        {
            base.OnCreate();

            m_EndFrameBarrier = World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_PathfindSetupSystem = World.GetOrCreateSystemManaged<PathfindSetupSystem>();
            m_GroundPollutionSystem = World.GetOrCreateSystemManaged<GroundPollutionSystem>();
            m_AirPollutionSystem = World.GetOrCreateSystemManaged<AirPollutionSystem>();
            m_NoisePollutionSystem = World.GetOrCreateSystemManaged<NoisePollutionSystem>();
            m_TelecomCoverageSystem = World.GetOrCreateSystemManaged<TelecomCoverageSystem>();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_TaxSystem = World.GetOrCreateSystemManaged<TaxSystem>();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_PropertyProcessingSystem = World.GetOrCreateSystemManaged<PropertyProcessingSystem>();
            m_CountResidentialPropertySystem = World.GetOrCreateSystemManaged<CountResidentialPropertySystem>();

            m_HomelessHouseholdQuery = SystemAPI.QueryBuilder()
                .WithAllRW<HomelessHousehold, PropertySeeker>()
                .WithAll<HouseholdCitizen>()
                .WithNone<MovingAway, TouristHousehold, CommuterHousehold>()
                .WithNone<CurrentBuilding, Deleted, Temp>()
                .Build();

            m_UnhousedHouseholdQuery = SystemAPI.QueryBuilder()
                .WithAllRW<Household, PropertySeeker>()
                .WithAll<HouseholdCitizen>()
                .WithNone<PropertyRenter, HomelessHousehold, MovingAway, TouristHousehold, CommuterHousehold>()
                .WithNone<CurrentBuilding, Deleted, Temp>()
                .Build();

            m_HouseholdQuery = SystemAPI.QueryBuilder()
                .WithAllRW<Household, PropertySeeker>()
                .WithAll<HouseholdCitizen, PropertyRenter>()
                .WithNone<HomelessHousehold, MovingAway, TouristHousehold, CommuterHousehold>()
                .WithNone<CurrentBuilding, Deleted, Temp>()
                .Build();

            m_EconomyParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<EconomyParameterData>()
                .Build();

            m_DemandParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<DemandParameterData>()
                .Build();

            m_HealthcareParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<HealthcareParameterData>()
                .Build();

            m_ParkParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<ParkParameterData>()
                .Build();

            m_EducationParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<EducationParameterData>()
                .Build();

            m_TelecomParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<TelecomParameterData>()
                .Build();

            m_GarbageParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<GarbageParameterData>()
                .Build();

            m_PoliceParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<PoliceConfigurationData>()
                .Build();

            m_CitizenHappinessParameterQuery = SystemAPI.QueryBuilder()
                .WithAll<CitizenHappinessParameterData>()
                .Build();

            m_FreePropertyQuery = SystemAPI.QueryBuilder()
                .WithAll<Building>()
                .WithAny<Abandoned, Game.Buildings.Park>()
                .WithNone<Deleted, Destroyed, Temp>()
                .AddAdditionalQuery()
                .WithAll<PropertyOnMarket, ResidentialProperty, Building>()
                .WithNone<Abandoned, Deleted, Destroyed, Temp, Condemned>()
                .Build();

            m_TripPriorityParametersQuery = SystemAPI.QueryBuilder()
                .WithAll<TripPriorityParametersData>()
                .Build();

            RequireForUpdate(m_EconomyParameterQuery);
            RequireForUpdate(m_HealthcareParameterQuery);
            RequireForUpdate(m_ParkParameterQuery);
            RequireForUpdate(m_EducationParameterQuery);
            RequireForUpdate(m_TelecomParameterQuery);
            RequireForUpdate(m_DemandParameterQuery);
            RequireForUpdate(m_TripPriorityParametersQuery);

            m_DefaultDistribution = new DebugWatchDistribution(persistent: true, relative: true);
            m_EvaluateDistributionLow = new DebugWatchDistribution(persistent: true, relative: true);
            m_EvaluateDistributionMedium = new DebugWatchDistribution(persistent: true, relative: true);
            m_EvaluateDistributionHigh = new DebugWatchDistribution(persistent: true, relative: true);
            m_EvaluateDistributionLowrent = new DebugWatchDistribution(persistent: true, relative: true);
            m_DebugStartFindHomeHomeless = new NativeValue<int>(Allocator.Persistent);
            m_DebugStartFindHomeNormal = new NativeValue<int>(Allocator.Persistent);
            m_DebugRetryInvalidTarget = new NativeValue<int>(Allocator.Persistent);
            m_DebugMoveAwayNoProperty = new NativeValue<int>(Allocator.Persistent);
            m_DebugKeptOldHome = new NativeValue<int>(Allocator.Persistent);
            m_DebugRentedNewProperty = new NativeValue<int>(Allocator.Persistent);
            m_DebugStartFindHomeHomelessCounter = new NativeCounter(Allocator.Persistent);
            m_DebugStartFindHomeNormalCounter = new NativeCounter(Allocator.Persistent);
            m_DebugRetryInvalidTargetCounter = new NativeCounter(Allocator.Persistent);
            m_DebugMoveAwayNoPropertyCounter = new NativeCounter(Allocator.Persistent);
            m_DebugKeptOldHomeCounter = new NativeCounter(Allocator.Persistent);
            m_DebugRentedNewPropertyCounter = new NativeCounter(Allocator.Persistent);
        }

        protected override void OnDestroy()
        {
            m_DefaultDistribution.Dispose();
            m_EvaluateDistributionLow.Dispose();
            m_EvaluateDistributionMedium.Dispose();
            m_EvaluateDistributionHigh.Dispose();
            m_EvaluateDistributionLowrent.Dispose();
            m_DebugStartFindHomeHomeless.Dispose();
            m_DebugStartFindHomeNormal.Dispose();
            m_DebugRetryInvalidTarget.Dispose();
            m_DebugMoveAwayNoProperty.Dispose();
            m_DebugKeptOldHome.Dispose();
            m_DebugRentedNewProperty.Dispose();
            m_DebugStartFindHomeHomelessCounter.Dispose();
            m_DebugStartFindHomeNormalCounter.Dispose();
            m_DebugRetryInvalidTargetCounter.Dispose();
            m_DebugMoveAwayNoPropertyCounter.Dispose();
            m_DebugKeptOldHomeCounter.Dispose();
            m_DebugRentedNewPropertyCounter.Dispose();
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            if (m_HomelessHouseholdQuery.IsEmpty && m_HouseholdQuery.IsEmpty && m_UnhousedHouseholdQuery.IsEmpty)
            {
                return;
            }

            NativeParallelHashMap<Entity, CachedPropertyInformation> cachedPropertyInfo = new NativeParallelHashMap<Entity, CachedPropertyInformation>(m_FreePropertyQuery.CalculateEntityCountWithoutFiltering(), Allocator.TempJob);
            NativeArray<GroundPollution> map = m_GroundPollutionSystem.GetMap(readOnly: true, out var dependencies);
            NativeArray<AirPollution> map2 = m_AirPollutionSystem.GetMap(readOnly: true, out var dependencies2);
            NativeArray<NoisePollution> map3 = m_NoisePollutionSystem.GetMap(readOnly: true, out var dependencies3);
            CellMapData<TelecomCoverage> data = m_TelecomCoverageSystem.GetData(readOnly: true, out var dependencies4);

           
            EntityTypeHandle entityTypeHandle = SystemAPI.GetEntityTypeHandle();
            ComponentLookup<BuildingPropertyData> buildingPropertiesRO = SystemAPI.GetComponentLookup<BuildingPropertyData>(isReadOnly: true);
            ComponentLookup<PrefabRef> prefabsRO = SystemAPI.GetComponentLookup<PrefabRef>(isReadOnly: true);
            ComponentLookup<BuildingData> buildingDatasRO = SystemAPI.GetComponentLookup<BuildingData>(isReadOnly: true);
            ComponentLookup<Household> householdsRO = SystemAPI.GetComponentLookup<Household>(isReadOnly: true);
            ComponentLookup<Abandoned> abandonedsRO = SystemAPI.GetComponentLookup<Abandoned>(isReadOnly: true);
            ComponentLookup<Game.Buildings.Park> parksRO = SystemAPI.GetComponentLookup<Game.Buildings.Park>(isReadOnly: true);

            PreparePropertyJob jobData = new PreparePropertyJob
            {
                m_EntityType = entityTypeHandle,
                m_BuildingProperties = buildingPropertiesRO,
                m_Prefabs = prefabsRO,
                m_BuildingDatas = buildingDatasRO,
                m_ParkDatas = SystemAPI.GetComponentLookup<ParkData>(isReadOnly: true),
                m_Renters = SystemAPI.GetBufferLookup<Renter>(isReadOnly: true),
                m_Households = householdsRO,
                m_Abandoneds = abandonedsRO,
                m_Parks = parksRO,
                m_PropertyData = cachedPropertyInfo.AsParallelWriter()
            };
            FindPropertyJob jobData2 = new FindPropertyJob
            {
                m_HomelessHouseholdChunks = m_HomelessHouseholdQuery.ToEntityListAsync(World.UpdateAllocator.ToAllocator, out JobHandle homelessChunksHandle),
                m_MovedInHouseholdChunks = m_HouseholdQuery.ToEntityListAsync(World.UpdateAllocator.ToAllocator, out JobHandle movedInChunksHandle),
                m_UnHousedHouseholdChunks = m_UnhousedHouseholdQuery.ToEntityListAsync(World.UpdateAllocator.ToAllocator, out JobHandle unHousedChunksHandle),
                //m_NormalChunkStartIndex = m_NormalChunkStartIndex,
                m_CachedPropertyInfo = cachedPropertyInfo,
                m_BuildingDatas = buildingDatasRO,
                m_PropertiesOnMarket = SystemAPI.GetComponentLookup<PropertyOnMarket>(isReadOnly: true),
                m_Availabilities = SystemAPI.GetBufferLookup<ResourceAvailability>(isReadOnly: true),
                m_SpawnableDatas = SystemAPI.GetComponentLookup<SpawnableBuildingData>(isReadOnly: true),
                m_BuildingProperties = buildingPropertiesRO,
                m_Buildings = SystemAPI.GetComponentLookup<Building>(isReadOnly: true),
                m_PathInformationBuffers = SystemAPI.GetBufferLookup<PathInformations>(isReadOnly: true),
                m_PrefabRefs = prefabsRO,
                m_ServiceCoverages = SystemAPI.GetBufferLookup<Game.Net.ServiceCoverage>(isReadOnly: true),
                m_Workers = SystemAPI.GetComponentLookup<Worker>(isReadOnly: true),
                m_Students = SystemAPI.GetComponentLookup<Game.Citizens.Student>(isReadOnly: true),
                m_PropertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(isReadOnly: true),
                m_HomelessHouseholds = SystemAPI.GetComponentLookup<HomelessHousehold>(isReadOnly: true),
                m_Citizens = SystemAPI.GetComponentLookup<Citizen>(isReadOnly: true),
                m_Crimes = SystemAPI.GetComponentLookup<CrimeProducer>(isReadOnly: true),
                m_Lockeds = SystemAPI.GetComponentLookup<Locked>(isReadOnly: true),
                m_Transforms = SystemAPI.GetComponentLookup<Transform>(isReadOnly: true),
                m_CityModifiers = SystemAPI.GetBufferLookup<CityModifier>(isReadOnly: true),
                m_HealthProblems = SystemAPI.GetComponentLookup<HealthProblem>(isReadOnly: true),
                m_Abandoneds = abandonedsRO,
                m_Parks = parksRO,
                m_OwnedVehicles = SystemAPI.GetBufferLookup<OwnedVehicle>(isReadOnly: true),
                m_ElectricityConsumers = SystemAPI.GetComponentLookup<ElectricityConsumer>(isReadOnly: true),
                m_WaterConsumers = SystemAPI.GetComponentLookup<WaterConsumer>(isReadOnly: true),
                m_GarbageProducers = SystemAPI.GetComponentLookup<GarbageProducer>(isReadOnly: true),
                m_MailProducers = SystemAPI.GetComponentLookup<MailProducer>(isReadOnly: true),
                m_Households = householdsRO,
                m_CurrentBuildings = SystemAPI.GetComponentLookup<CurrentBuilding>(isReadOnly: true),
                m_CurrentTransports = SystemAPI.GetComponentLookup<CurrentTransport>(isReadOnly: true),
                m_PathInformations = SystemAPI.GetComponentLookup<PathInformation>(isReadOnly: true),
                m_CitizenBuffers = SystemAPI.GetBufferLookup<HouseholdCitizen>(isReadOnly: true),
                m_Resources = SystemAPI.GetBufferLookup<Resources>(isReadOnly: true),
                m_PropertySeekers = SystemAPI.GetComponentLookup<PropertySeeker>(isReadOnly: false),
                m_PollutionMap = map,
                m_AirPollutionMap = map2,
                m_NoiseMap = map3,
                m_TelecomCoverages = data,
                m_ResidentialPropertyData = m_CountResidentialPropertySystem.GetResidentialPropertyData(),
                m_HealthcareParameters = m_HealthcareParameterQuery.GetSingleton<HealthcareParameterData>(),
                m_ParkParameters = m_ParkParameterQuery.GetSingleton<ParkParameterData>(),
                m_EducationParameters = m_EducationParameterQuery.GetSingleton<EducationParameterData>(),
                m_TelecomParameters = m_TelecomParameterQuery.GetSingleton<TelecomParameterData>(),
                m_GarbageParameters = m_GarbageParameterQuery.GetSingleton<GarbageParameterData>(),
                m_PoliceParameters = m_PoliceParameterQuery.GetSingleton<PoliceConfigurationData>(),
                m_CitizenHappinessParameterData = m_CitizenHappinessParameterQuery.GetSingleton<CitizenHappinessParameterData>(),
                m_TaxRates = m_TaxSystem.GetTaxRates(),
                m_EconomyParameters = m_EconomyParameterQuery.GetSingleton<EconomyParameterData>(),
                m_TripPriorityParameters = m_TripPriorityParametersQuery.GetSingleton<TripPriorityParametersData>(),
                m_SimulationFrame = m_SimulationSystem.frameIndex,
                m_RentActionQueue = m_PropertyProcessingSystem.GetRentActionQueue(out var deps).AsParallelWriter(),
                m_City = m_CitySystem.City,
                m_PathfindQueue = m_PathfindSetupSystem.GetQueue(this, 80, UPDATE_INTERVAL).AsParallelWriter(),
                m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer(),
                m_DebugStartFindHomeHomelessCounter = m_DebugStartFindHomeHomelessCounter.ToConcurrent(),
                m_DebugStartFindHomeNormalCounter = m_DebugStartFindHomeNormalCounter.ToConcurrent(),
                m_DebugRetryInvalidTargetCounter = m_DebugRetryInvalidTargetCounter.ToConcurrent(),
                m_DebugMoveAwayNoPropertyCounter = m_DebugMoveAwayNoPropertyCounter.ToConcurrent(),
                m_DebugKeptOldHomeCounter = m_DebugKeptOldHomeCounter.ToConcurrent(),
                m_DebugRentedNewPropertyCounter = m_DebugRentedNewPropertyCounter.ToConcurrent()
            };
            //m_NormalChunkStartIndex = unchecked(m_NormalChunkStartIndex + kMaxProcessNormalHouseholdPerUpdate);
            JobHandle job = JobChunkExtensions.ScheduleParallel(jobData, m_FreePropertyQuery, Dependency);
            JobHandle allPrepareDeps = JobHandle.CombineDependencies(job, homelessChunksHandle, movedInChunksHandle);
            JobHandle allPrepareDeps2 = JobHandle.CombineDependencies(allPrepareDeps, unHousedChunksHandle);
            Dependency = IJobExtensions.Schedule(jobData2, JobUtils.CombineDependencies(allPrepareDeps2, dependencies, dependencies3, dependencies2, dependencies4, deps));
            SumDebugCountersJob jobData3 = new SumDebugCountersJob
            {
                m_DebugStartFindHomeHomelessCounter = m_DebugStartFindHomeHomelessCounter,
                m_DebugStartFindHomeNormalCounter = m_DebugStartFindHomeNormalCounter,
                m_DebugRetryInvalidTargetCounter = m_DebugRetryInvalidTargetCounter,
                m_DebugMoveAwayNoPropertyCounter = m_DebugMoveAwayNoPropertyCounter,
                m_DebugKeptOldHomeCounter = m_DebugKeptOldHomeCounter,
                m_DebugRentedNewPropertyCounter = m_DebugRentedNewPropertyCounter,
                m_DebugStartFindHomeHomeless = m_DebugStartFindHomeHomeless,
                m_DebugStartFindHomeNormal = m_DebugStartFindHomeNormal,
                m_DebugRetryInvalidTarget = m_DebugRetryInvalidTarget,
                m_DebugMoveAwayNoProperty = m_DebugMoveAwayNoProperty,
                m_DebugKeptOldHome = m_DebugKeptOldHome,
                m_DebugRentedNewProperty = m_DebugRentedNewProperty
            };
            Dependency = IJobExtensions.Schedule(jobData3, Dependency);
            m_EndFrameBarrier.AddJobHandleForProducer(Dependency);
            m_PathfindSetupSystem.AddQueueWriter(Dependency);
            m_PropertyProcessingSystem.AddWriter(Dependency);
            m_AirPollutionSystem.AddReader(Dependency);
            m_NoisePollutionSystem.AddReader(Dependency);
            m_GroundPollutionSystem.AddReader(Dependency);
            m_TelecomCoverageSystem.AddReader(Dependency);
            m_TaxSystem.AddReader(Dependency);
            cachedPropertyInfo.Dispose(Dependency);
        }
    }
}
