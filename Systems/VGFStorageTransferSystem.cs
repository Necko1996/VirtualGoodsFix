using Game;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Routes;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace VirtualGoodsFix.Systems
{
    public partial class VGFStorageTransferSystem : GameSystemBase
    {
        private struct StorageTransferEvent
        {
            public Entity m_Source;

            public Entity m_Destination;

            public float m_Distance;

            public Resource m_Resource;

            public int m_Amount;
        }

        [BurstCompile]
        private struct TransferJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public ComponentTypeHandle<StorageTransfer> m_TransferType;

            [ReadOnly]
            public ComponentTypeHandle<PrefabRef> m_PrefabType;

            [ReadOnly]
            public BufferTypeHandle<Game.Economy.Resources> m_ResourceType;

            [ReadOnly]
            public ComponentLookup<StorageLimitData> m_Limits;

            [ReadOnly]
            public ComponentLookup<PathInformation> m_PathInformation;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_Properties;

            [ReadOnly]
            public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

            [ReadOnly]
            public ComponentLookup<StorageCompanyData> m_StorageCompanyDatas;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_Prefabs;

            [ReadOnly]
            public BufferLookup<Game.Economy.Resources> m_Resources;

            [ReadOnly]
            public BufferLookup<InstalledUpgrade> m_InstalledUpgrades;

            [ReadOnly]
            public BufferLookup<StorageTransferRequest> m_StorageTransferRequests;

            [ReadOnly]
            public BufferLookup<GuestVehicle> m_GuestVehicles;

            [ReadOnly]
            public BufferLookup<LayoutElement> m_LayoutElements;

            [ReadOnly]
            public ComponentLookup<Game.Vehicles.DeliveryTruck> m_DeliveryTrucks;

            [ReadOnly]
            public ComponentLookup<ResourceData> m_ResourceDatas;

            [ReadOnly]
            public ComponentLookup<SpawnableBuildingData> m_SpawnableDatas;

            [ReadOnly]
            public ComponentLookup<BuildingData> m_BuildingDatas;

            [ReadOnly]
            public ComponentLookup<Game.Buildings.CargoTransportStation> m_CargoTransportStations;

            [ReadOnly]
            public ResourcePrefabs m_ResourcePrefabs;

            public NativeQueue<SetupQueueItem>.ParallelWriter m_PathfindQueue;

            public NativeQueue<StorageTransferEvent>.ParallelWriter m_TransferQueue;

            [ReadOnly]
            public DeliveryTruckSelectData m_DeliveryTruckSelectData;

            public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

            public RandomSeed m_RandomSeed;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<StorageTransfer> nativeArray = chunk.GetNativeArray(ref m_TransferType);
                NativeArray<Entity> nativeArray2 = chunk.GetNativeArray(m_EntityType);
                NativeArray<PrefabRef> nativeArray3 = chunk.GetNativeArray(ref m_PrefabType);
                BufferAccessor<Game.Economy.Resources> bufferAccessor = chunk.GetBufferAccessor(ref m_ResourceType);
                Unity.Mathematics.Random random = m_RandomSeed.GetRandom(unfilteredChunkIndex);
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity entity = nativeArray2[i];
                    bool hasPathInfo = m_PathInformation.HasComponent(entity);
                    PathInformation pathInformation = default;
                    if (hasPathInfo)
                    {
                        pathInformation = m_PathInformation[entity];
                        if ((pathInformation.m_State & PathFlags.Pending) != 0)
                        {
                            continue;
                        }
                    }

                    StorageTransfer storageTransfer = nativeArray[i];
                    Entity prefab = nativeArray3[i].m_Prefab;
                    if (!m_Limits.HasComponent(prefab) || !m_StorageCompanyDatas.HasComponent(prefab))
                    {
                        CleanupTransferComponents(unfilteredChunkIndex, entity);
                        continue;
                    }

                    StorageCompanyData data = m_StorageCompanyDatas[prefab];
                    if (m_InstalledUpgrades.HasBuffer(entity))
                    {
                        UpgradeUtils.CombineStats(ref data, m_InstalledUpgrades[entity], ref m_Prefabs, ref m_StorageCompanyDatas);
                    }

                    int num = EconomyUtils.CountResources(data.m_StoredResources);
                    if (num == 0)
                    {
                        CleanupTransferComponents(unfilteredChunkIndex, entity);
                        continue;
                    }

                    int num2 = GetStorageLimit(entity, prefab, ref m_Limits, ref m_InstalledUpgrades, ref m_Prefabs, ref m_Properties, ref m_SpawnableDatas, ref m_BuildingDatas, ref m_OutsideConnections, ref m_CargoTransportStations) / num;
                    if (num2 <= 0)
                    {
                        CleanupTransferComponents(unfilteredChunkIndex, entity);
                        continue;
                    }

                    DynamicBuffer<Game.Economy.Resources> resources = bufferAccessor[i];
                    int resources2 = EconomyUtils.GetResources(storageTransfer.m_Resource, resources);
                    bool isSourceCargoStation = m_CargoTransportStations.HasComponent(entity);
                    bool isExcessExport = isSourceCargoStation && storageTransfer.m_Amount > 0 && resources2 > num2;

                    if (hasPathInfo)
                    {
                        Entity entity2 = ((storageTransfer.m_Amount < 0) ? pathInformation.m_Origin : pathInformation.m_Destination);
                        bool isOutsideConnection = m_OutsideConnections.HasComponent(entity2);
                        bool isCargoStation = m_CargoTransportStations.HasComponent(entity2);
                        bool isSourceOutsideConnection = m_OutsideConnections.HasComponent(entity);
                        bool isSourceWarehouse = m_Properties.HasComponent(entity) && !isSourceCargoStation && !isSourceOutsideConnection;
                        bool isTargetWarehouse = m_Properties.HasComponent(entity2) && !isCargoStation && !isOutsideConnection;
                        if (isSourceWarehouse && isTargetWarehouse)
                        {
                            CleanupTransferComponents(unfilteredChunkIndex, entity);
                            continue;
                        }
                        if (isExcessExport && !isOutsideConnection)
                        {
                            CleanupTransferComponents(unfilteredChunkIndex, entity);
                            continue;
                        }
                        if ((m_Properties.HasComponent(entity2) || isOutsideConnection || isCargoStation) && entity != entity2 && m_Prefabs.HasComponent(entity2) && m_Resources.HasBuffer(entity2))
                        {
                            prefab = m_Prefabs[entity2].m_Prefab;
                            if (!m_Limits.HasComponent(prefab) || !UpgradeUtils.TryGetCombinedComponent(entity2, out data, ref m_Prefabs, ref m_StorageCompanyDatas, ref m_InstalledUpgrades))
                            {
                                CleanupTransferComponents(unfilteredChunkIndex, entity);
                                continue;
                            }

                            num = EconomyUtils.CountResources(data.m_StoredResources);
                            if (num == 0)
                            {
                                CleanupTransferComponents(unfilteredChunkIndex, entity);
                                continue;
                            }

                            int targetCapacity = GetStorageLimit(entity2, prefab, ref m_Limits, ref m_InstalledUpgrades, ref m_Prefabs, ref m_Properties, ref m_SpawnableDatas, ref m_BuildingDatas, ref m_OutsideConnections, ref m_CargoTransportStations) / num;
                            int availableSourceAmount = resources2;
                            if (storageTransfer.m_Amount > 0)
                            {
                                long projectedSourceStock = GetProjectedResourceStock(entity, storageTransfer.m_Resource, resources, ref m_DeliveryTrucks, ref m_GuestVehicles, ref m_LayoutElements, ref m_StorageTransferRequests);
                                availableSourceAmount = (int)math.clamp(projectedSourceStock, 0L, (long)math.max(0, resources2));
                            }
                            long projectedTargetStock = GetProjectedResourceStock(entity2, storageTransfer.m_Resource, m_Resources[entity2], ref m_DeliveryTrucks, ref m_GuestVehicles, ref m_LayoutElements, ref m_StorageTransferRequests);
                            storageTransfer.m_Amount = ResolveTransferAmount(storageTransfer.m_Amount, availableSourceAmount, num2, projectedTargetStock, targetCapacity, isOutsideConnection, isCargoStation);

                            if (storageTransfer.m_Amount != 0)
                            {
                                m_DeliveryTruckSelectData.TrySelectItem(ref random, storageTransfer.m_Resource, math.abs(storageTransfer.m_Amount), out var item);
                                if (item.m_Capacity > 0 && (isExcessExport || (float)item.m_Cost / (float)math.min(math.abs(storageTransfer.m_Amount), item.m_Capacity) <= kMaxTransportUnitCost))
                                {
                                    int num5 = math.abs(storageTransfer.m_Amount) / item.m_Capacity * item.m_Capacity;
                                    int remainder = math.abs(storageTransfer.m_Amount) - num5;
                                    if (num5 != 0 && remainder > 0)
                                    {
                                        m_DeliveryTruckSelectData.TrySelectItem(ref random, storageTransfer.m_Resource, remainder, out item);
                                        if (!isExcessExport && (float)item.m_Cost / (float)remainder > kMaxTransportUnitCost)
                                        {
                                            storageTransfer.m_Amount = ((storageTransfer.m_Amount > 0) ? num5 : (-num5));
                                        }
                                    }

                                    if (storageTransfer.m_Amount != 0)
                                    {
                                        m_TransferQueue.Enqueue(new StorageTransferEvent
                                        {
                                            m_Amount = storageTransfer.m_Amount,
                                            m_Destination = entity2,
                                            m_Source = entity,
                                            m_Distance = pathInformation.m_Distance,
                                            m_Resource = storageTransfer.m_Resource
                                        });
                                    }
                                }
                            }

                            CleanupTransferComponents(unfilteredChunkIndex, entity);
                        }
                        else
                        {
                            CleanupTransferComponents(unfilteredChunkIndex, entity);
                        }
                    }
                    else
                    {
                        float fillProportion = (float)resources2 / (float)num2;
                        FindTarget(unfilteredChunkIndex, entity, storageTransfer.m_Resource, storageTransfer.m_Amount, fillProportion, num2, isExcessExport);
                    }
                }
            }

            private void CleanupTransferComponents(int chunkIndex, Entity entity)
            {
                m_CommandBuffer.RemoveComponent<StorageTransfer>(chunkIndex, entity);
                m_CommandBuffer.RemoveComponent<PathInformation>(chunkIndex, entity);
                m_CommandBuffer.RemoveComponent<PathElement>(chunkIndex, entity);
            }

            private void FindTarget(int chunkIndex, Entity storage, Resource resource, int amount, float fillProportion, int capacity, bool forceOutsideConnection)
            {
                m_CommandBuffer.AddComponent(chunkIndex, storage, new PathInformation
                {
                    m_State = PathFlags.Pending
                });
                m_CommandBuffer.AddBuffer<PathElement>(chunkIndex, storage);
                float transportCost = EconomyUtils.GetTransportCost(
                    1f, 
                    math.min(math.abs(amount), 500000), 
                    m_ResourceDatas[m_ResourcePrefabs[resource]].m_Weight, 
                    forceOutsideConnection ? StorageTransferFlags.Transport : StorageTransferFlags.Car
                );
                PathfindParameters parameters = new PathfindParameters
                {
                    m_MaxSpeed = 111.111115f,
                    m_WalkSpeed = 5.555556f,
                    m_Weights = new PathfindWeights(0.01f, 0.01f, transportCost, 0.01f),
                    m_Methods = (PathMethod.Road | PathMethod.CargoTransport | PathMethod.CargoLoading),
                    m_IgnoredRules = (RuleFlags.ForbidSlowTraffic | RuleFlags.AvoidBicycles)
                };
                SetupQueueTarget a = new SetupQueueTarget
                {
                    m_Type = SetupTargetType.CurrentLocation,
                    m_Methods = (PathMethod.Road | PathMethod.CargoLoading),
                    m_RoadTypes = RoadTypes.Car,
                };
                SetupQueueTarget b = new SetupQueueTarget
                {
                    m_Type = forceOutsideConnection ? SetupTargetType.OutsideConnection : SetupTargetType.StorageTransfer,
                    m_Methods = forceOutsideConnection ? (PathMethod.CargoTransport | PathMethod.CargoLoading) : (PathMethod.Road | PathMethod.CargoLoading),
                    m_RoadTypes = forceOutsideConnection ? RoadTypes.None : RoadTypes.Car,
                    m_Entity = storage,
                    m_Resource = resource,
                    m_Value = amount,
                    m_Value2 = fillProportion,
                    m_Value3 = capacity
                };
                if (amount < 0)
                {
                    CommonUtils.Swap(ref a, ref b);
                }
                SetupQueueItem value = new SetupQueueItem(storage, parameters, a, b);
                m_PathfindQueue.Enqueue(value);
            }
        }

        [BurstCompile]
        private struct HandleTransfersJob : IJob
        {
            public NativeQueue<StorageTransferEvent> m_TransferQueue;

            public BufferLookup<TradeCost> m_TradeCosts;

            public ComponentLookup<Game.Companies.StorageCompany> m_StorageCompanies;

            [ReadOnly]
            public ComponentLookup<Game.Net.CarLane> m_CarLaneData;

            [ReadOnly]
            public ComponentLookup<Game.Net.TrackLane> m_TrackLaneData;

            [ReadOnly]
            public ComponentLookup<Game.Net.PedestrianLane> m_PedestrianLaneData;

            [ReadOnly]
            public ComponentLookup<Game.Net.ConnectionLane> m_ConnectionLaneData;

            [ReadOnly]
            public ComponentLookup<Owner> m_OwnerData;

            [ReadOnly]
            public BufferLookup<Renter> m_Renters;

            [ReadOnly]
            public ComponentLookup<Connected> m_ConnectedData;

            [ReadOnly]
            public ComponentLookup<Game.Routes.Segment> m_SegmentData;

            [ReadOnly]
            public BufferLookup<RouteWaypoint> m_RouteWaypoints;

            [ReadOnly]
            public ComponentLookup<PathInformation> m_PathInfos;

            [ReadOnly]
            public BufferLookup<PathElement> m_Paths;

            [ReadOnly]
            public ComponentLookup<Building> m_Buildings;

            [ReadOnly]
            public ComponentLookup<Curve> m_Curves;

            [ReadOnly]
            public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

            [ReadOnly]
            public ComponentLookup<CityServiceUpkeep> m_CityServiceUpkeeps;

            [ReadOnly]
            public ComponentLookup<StorageLimitData> m_Limits;

            [ReadOnly]
            public ComponentLookup<StorageCompanyData> m_StorageCompanyDatas;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_Prefabs;

            [ReadOnly]
            public BufferLookup<InstalledUpgrade> m_InstalledUpgrades;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_Properties;

            [ReadOnly]
            public ComponentLookup<SpawnableBuildingData> m_SpawnableDatas;

            [ReadOnly]
            public ComponentLookup<BuildingData> m_BuildingDatas;

            [ReadOnly]
            public ComponentLookup<Game.Buildings.CargoTransportStation> m_CargoTransportStations;

            [ReadOnly]
            public ComponentLookup<Game.Vehicles.DeliveryTruck> m_DeliveryTrucks;

            [ReadOnly]
            public BufferLookup<GuestVehicle> m_GuestVehicles;

            [ReadOnly]
            public BufferLookup<LayoutElement> m_LayoutElements;

            [ReadOnly]
            public ResourcePrefabs m_ResourcePrefabs;

            [ReadOnly]
            public ComponentLookup<ResourceData> m_ResourceDatas;

            public ComponentLookup<CompanyStatisticData> m_CompanyStatistics;

            public BufferLookup<StorageTransferRequest> m_Requests;

            public BufferLookup<Game.Economy.Resources> m_Resources;

            public Entity m_City;

            private Entity GetStorageCompanyFromLane(Entity entity)
            {
                while (m_OwnerData.HasComponent(entity))
                {
                    entity = m_OwnerData[entity].m_Owner;
                    if (m_StorageCompanies.HasComponent(entity))
                    {
                        return entity;
                    }
                    if (!m_Renters.HasBuffer(entity))
                    {
                        continue;
                    }
                    DynamicBuffer<Renter> dynamicBuffer = m_Renters[entity];
                    for (int i = 0; i < dynamicBuffer.Length; i++)
                    {
                        Entity renter = dynamicBuffer[i].m_Renter;
                        if (m_StorageCompanies.HasComponent(renter))
                        {
                            return renter;
                        }
                    }
                }
                return Entity.Null;
            }

            private Entity GetStorageCompanyFromWaypoint(Entity entity)
            {
                if (m_ConnectedData.HasComponent(entity))
                {
                    entity = m_ConnectedData[entity].m_Connected;
                    while (true)
                    {
                        if (m_StorageCompanies.HasComponent(entity))
                        {
                            return entity;
                        }
                        if (m_Renters.HasBuffer(entity))
                        {
                            DynamicBuffer<Renter> dynamicBuffer = m_Renters[entity];
                            for (int i = 0; i < dynamicBuffer.Length; i++)
                            {
                                Entity renter = dynamicBuffer[i].m_Renter;
                                if (m_StorageCompanies.HasComponent(renter))
                                {
                                    return renter;
                                }
                            }
                        }
                        if (!m_OwnerData.HasComponent(entity))
                        {
                            break;
                        }
                        entity = m_OwnerData[entity].m_Owner;
                    }
                }
                return Entity.Null;
            }

            private void GetStorageCompaniesFromSegment(Entity entity, out Entity startCompany, out Entity endCompany)
            {
                Entity owner = m_OwnerData[entity].m_Owner;
                Game.Routes.Segment segment = m_SegmentData[entity];
                DynamicBuffer<RouteWaypoint> dynamicBuffer = m_RouteWaypoints[owner];
                int num = segment.m_Index + 1;
                if (num == dynamicBuffer.Length)
                {
                    num = 0;
                }
                startCompany = GetStorageCompanyFromWaypoint(dynamicBuffer[segment.m_Index].m_Waypoint);
                endCompany = GetStorageCompanyFromWaypoint(dynamicBuffer[num].m_Waypoint);
            }

            private int ClampToAvailableStationSpace(Entity station, Resource resource, int absAmount)
            {
                if (absAmount <= 0 || !m_CargoTransportStations.HasComponent(station) || !m_Prefabs.HasComponent(station) || !m_Resources.HasBuffer(station))
                {
                    return absAmount;
                }

                Entity prefab = m_Prefabs[station].m_Prefab;
                if (!m_Limits.HasComponent(prefab) || !UpgradeUtils.TryGetCombinedComponent(station, out var data, ref m_Prefabs, ref m_StorageCompanyDatas, ref m_InstalledUpgrades))
                {
                    return 0;
                }

                int resourceCount = EconomyUtils.CountResources(data.m_StoredResources);
                if (resourceCount == 0)
                {
                    return 0;
                }

                int stationCapacity = GetStorageLimit(station, prefab, ref m_Limits, ref m_InstalledUpgrades, ref m_Prefabs, ref m_Properties, ref m_SpawnableDatas, ref m_BuildingDatas, ref m_OutsideConnections, ref m_CargoTransportStations) / resourceCount;
                long projectedStock = GetProjectedResourceStock(station, resource, m_Resources[station], ref m_DeliveryTrucks, ref m_GuestVehicles, ref m_LayoutElements, ref m_Requests);
                long freeSpace = math.max(0L, (long)stationCapacity - math.max(0L, projectedStock));
                return math.min((int)math.min(freeSpace, (long)int.MaxValue), absAmount);
            }

            private int RevalidateTransferAmount(StorageTransferEvent item)
            {
                if (!m_Prefabs.HasComponent(item.m_Source) || !m_Prefabs.HasComponent(item.m_Destination) || !m_Resources.HasBuffer(item.m_Source) || !m_Resources.HasBuffer(item.m_Destination))
                {
                    return 0;
                }

                Entity sourcePrefab = m_Prefabs[item.m_Source].m_Prefab;
                Entity destPrefab = m_Prefabs[item.m_Destination].m_Prefab;
                if (!m_Limits.HasComponent(sourcePrefab) || !m_Limits.HasComponent(destPrefab))
                {
                    return 0;
                }

                if (!UpgradeUtils.TryGetCombinedComponent(item.m_Source, out var sourceData, ref m_Prefabs, ref m_StorageCompanyDatas, ref m_InstalledUpgrades) ||
                    !UpgradeUtils.TryGetCombinedComponent(item.m_Destination, out var destData, ref m_Prefabs, ref m_StorageCompanyDatas, ref m_InstalledUpgrades))
                {
                    return 0;
                }

                int sourceResourceCount = EconomyUtils.CountResources(sourceData.m_StoredResources);
                int destResourceCount = EconomyUtils.CountResources(destData.m_StoredResources);
                if (sourceResourceCount == 0 || destResourceCount == 0)
                {
                    return 0;
                }

                int sourceCapacity = GetStorageLimit(item.m_Source, sourcePrefab, ref m_Limits, ref m_InstalledUpgrades, ref m_Prefabs, ref m_Properties, ref m_SpawnableDatas, ref m_BuildingDatas, ref m_OutsideConnections, ref m_CargoTransportStations) / sourceResourceCount;
                int targetCapacity = GetStorageLimit(item.m_Destination, destPrefab, ref m_Limits, ref m_InstalledUpgrades, ref m_Prefabs, ref m_Properties, ref m_SpawnableDatas, ref m_BuildingDatas, ref m_OutsideConnections, ref m_CargoTransportStations) / destResourceCount;
                if (sourceCapacity <= 0)
                {
                    return 0;
                }

                int sourceAmount = EconomyUtils.GetResources(item.m_Resource, m_Resources[item.m_Source]);
                int availableSourceAmount = sourceAmount;
                if (item.m_Amount > 0)
                {
                    long projectedSourceStock = GetProjectedResourceStock(item.m_Source, item.m_Resource, m_Resources[item.m_Source], ref m_DeliveryTrucks, ref m_GuestVehicles, ref m_LayoutElements, ref m_Requests);
                    availableSourceAmount = (int)math.clamp(projectedSourceStock, 0L, (long)math.max(0, sourceAmount));
                }
                long projectedTargetStock = GetProjectedResourceStock(item.m_Destination, item.m_Resource, m_Resources[item.m_Destination], ref m_DeliveryTrucks, ref m_GuestVehicles, ref m_LayoutElements, ref m_Requests);
                bool isOutsideConnection = m_OutsideConnections.HasComponent(item.m_Destination);
                bool isCargoStation = m_CargoTransportStations.HasComponent(item.m_Destination);

                return ResolveTransferAmount(item.m_Amount, availableSourceAmount, sourceCapacity, projectedTargetStock, targetCapacity, isOutsideConnection, isCargoStation);
            }

            private float HandleCargoPath(
                PathInformation pathInformation,
                DynamicBuffer<PathElement> path,
                Resource resource,
                ref int signedAmount,
                float weight,
                bool requireCargoTransport,
                bool allowIntermediateOverflow
            )
            {
                int absAmount = math.abs(signedAmount);
                if (absAmount == 0)
                {
                    return 0f;
                }

                bool hasCargoTransportLeg = false;
                Entity previewEntity = pathInformation.m_Origin;
                for (int i = 0; i < path.Length; i++)
                {
                    Entity target = path[i].m_Target;
                    if (m_PedestrianLaneData.HasComponent(target))
                    {
                        Entity storageCompanyFromLane = GetStorageCompanyFromLane(target);
                        if (storageCompanyFromLane != Entity.Null && storageCompanyFromLane != previewEntity)
                        {
                            if (!allowIntermediateOverflow && storageCompanyFromLane != pathInformation.m_Destination)
                            {
                                absAmount = ClampToAvailableStationSpace(storageCompanyFromLane, resource, absAmount);
                                if (absAmount == 0)
                                {
                                    signedAmount = 0;
                                    return 0f;
                                }
                            }
                            previewEntity = storageCompanyFromLane;
                        }
                    }
                    else if (m_SegmentData.HasComponent(target))
                    {
                        hasCargoTransportLeg = true;
                        GetStorageCompaniesFromSegment(target, out var startCompany, out var endCompany);
                        if (startCompany != Entity.Null && startCompany != previewEntity)
                        {
                            if (!allowIntermediateOverflow && startCompany != pathInformation.m_Destination)
                            {
                                absAmount = ClampToAvailableStationSpace(startCompany, resource, absAmount);
                                if (absAmount == 0)
                                {
                                    signedAmount = 0;
                                    return 0f;
                                }
                            }
                            previewEntity = startCompany;
                        }
                        if (endCompany != Entity.Null && endCompany != previewEntity)
                        {
                            if (!allowIntermediateOverflow && endCompany != pathInformation.m_Destination)
                            {
                                absAmount = ClampToAvailableStationSpace(endCompany, resource, absAmount);
                                if (absAmount == 0)
                                {
                                    signedAmount = 0;
                                    return 0f;
                                }
                            }
                            previewEntity = endCompany;
                        }
                    }
                }

                if (requireCargoTransport && !hasCargoTransportLeg)
                {
                    signedAmount = 0;
                    return 0f;
                }

                float num = 0f;
                float num2 = 0f;
                Entity entity = pathInformation.m_Origin;
                StorageTransferFlags storageTransferFlags = (StorageTransferFlags)0;
                int num3 = path.Length;
                int num4 = 0;
                for (int i = 0; i < path.Length; i++)
                {
                    Entity target = path[i].m_Target;
                    if (m_Curves.HasComponent(target))
                    {
                        num2 += m_Curves[target].m_Length * math.abs(path[i].m_TargetDelta.y - path[i].m_TargetDelta.x);
                    }
                    if (m_CarLaneData.HasComponent(target))
                    {
                        storageTransferFlags |= StorageTransferFlags.Car;
                        num3 = math.min(num3, i);
                        num4 = math.max(num4, i + 1);
                    }
                    else if (m_TrackLaneData.HasComponent(target))
                    {
                        storageTransferFlags |= StorageTransferFlags.Track;
                        num3 = math.min(num3, i);
                        num4 = math.max(num4, i + 1);
                    }
                    else if (m_PedestrianLaneData.HasComponent(target))
                    {
                        Entity storageCompanyFromLane = GetStorageCompanyFromLane(target);
                        if (storageCompanyFromLane != Entity.Null && storageCompanyFromLane != entity)
                        {
                            num += AddCargoPathSection(entity, storageCompanyFromLane, path, num3, num4 - num3, storageTransferFlags, resource, absAmount, weight, num2);
                            entity = storageCompanyFromLane;
                            storageTransferFlags = (StorageTransferFlags)0;
                            num3 = path.Length;
                            num4 = 0;
                            num2 = 0f;
                        }
                    }
                    else if (m_ConnectionLaneData.HasComponent(target))
                    {
                        Game.Net.ConnectionLane connectionLane = m_ConnectionLaneData[target];
                        if ((connectionLane.m_Flags & ConnectionLaneFlags.Road) != 0)
                        {
                            storageTransferFlags |= StorageTransferFlags.Car;
                            num3 = math.min(num3, i);
                            num4 = math.max(num4, i + 1);
                        }
                        else if ((connectionLane.m_Flags & ConnectionLaneFlags.Track) != 0)
                        {
                            storageTransferFlags |= StorageTransferFlags.Track;
                            num3 = math.min(num3, i);
                            num4 = math.max(num4, i + 1);
                        }
                    }
                    else if (m_SegmentData.HasComponent(target))
                    {
                        GetStorageCompaniesFromSegment(target, out var startCompany, out var endCompany);
                        if (startCompany != Entity.Null && startCompany != entity)
                        {
                            num += AddCargoPathSection(entity, startCompany, path, num3, num4 - num3, storageTransferFlags, resource, absAmount, weight, num2);
                            entity = startCompany;
                            storageTransferFlags = (StorageTransferFlags)0;
                            num3 = path.Length;
                            num4 = 0;
                            num2 = 0f;
                        }
                        storageTransferFlags |= StorageTransferFlags.Transport;
                        if (endCompany != Entity.Null && endCompany != entity)
                        {
                            num += AddCargoPathSection(entity, endCompany, path, num3, num4 - num3, storageTransferFlags, resource, absAmount, weight, num2);
                            entity = endCompany;
                            storageTransferFlags = (StorageTransferFlags)0;
                            num3 = path.Length;
                            num4 = 0;
                            num2 = 0f;
                        }
                    }
                }
                if (pathInformation.m_Destination != entity)
                {
                    num += AddCargoPathSection(entity, pathInformation.m_Destination, path, num3, num4 - num3, storageTransferFlags, resource, absAmount, weight, num2);
                }
                signedAmount = ((signedAmount > 0) ? absAmount : (-absAmount));
                return num;
            }

            private void AddRequest(DynamicBuffer<StorageTransferRequest> requests, Entity destination, StorageTransferFlags flags, Resource resource, int amount)
            {
                if (m_Buildings.HasComponent(destination) && BuildingUtils.CheckOption(m_Buildings[destination], BuildingOption.Inactive))
                {
                    return;
                }
                int absAmount = math.abs(amount);
                if (absAmount == 0)
                {
                    return;
                }
                bool incoming = (flags & StorageTransferFlags.Incoming) != 0;
                for (int i = 0; i < requests.Length; i++)
                {
                    ref StorageTransferRequest existing = ref requests.ElementAt(i);
                    if (existing.m_Target != destination || existing.m_Resource != resource)
                    {
                        continue;
                    }
                    bool existingIncoming = (existing.m_Flags & StorageTransferFlags.Incoming) != 0;
                    if (existingIncoming == incoming)
                    {
                        long summed = (long)existing.m_Amount + absAmount;
                        existing.m_Amount = (int)math.min(summed, (long)int.MaxValue);
                        return;
                    }
                    if (existing.m_Amount > absAmount)
                    {
                        existing.m_Amount -= absAmount;
                        return;
                    }
                    absAmount -= existing.m_Amount;
                    requests.RemoveAtSwapBack(i);
                    i--;
                    if (absAmount == 0)
                    {
                        return;
                    }
                }


                requests.Add(new StorageTransferRequest
                {
                    m_Amount = absAmount,
                    m_Resource = resource,
                    m_Target = destination,
                    m_Flags = flags
                });
            }

            private float AddCargoPathSection(Entity origin, Entity destination, DynamicBuffer<PathElement> path, int startIndex, int length, StorageTransferFlags flags, Resource resource, int amount, float weight, float distance)
            {
                if (m_Requests.HasBuffer(origin) && m_Requests.HasBuffer(destination))
                {
                    int absAmount = math.abs(amount);
                    DynamicBuffer<StorageTransferRequest> requests = m_Requests[origin];
                    AddRequest(requests, destination, flags, resource, absAmount);
                    requests = m_Requests[destination];
                    AddRequest(requests, origin, flags | StorageTransferFlags.Incoming, resource, absAmount);
                    return EconomyUtils.GetTransportCost(distance, absAmount, weight, flags);
                }
                return 0f;
            }

            public void Execute()
            {
                DynamicBuffer<TradeCost> costs = m_TradeCosts[m_City];
                StorageTransferEvent item;
                while (m_TransferQueue.TryDequeue(out item))
                {
                    if (!m_PathInfos.HasComponent(item.m_Source) || !m_Paths.HasBuffer(item.m_Source))
                    {
                        continue;
                    }
                    if (!m_TradeCosts.HasBuffer(item.m_Source) || !m_TradeCosts.HasBuffer(item.m_Destination) || !m_StorageCompanies.HasComponent(item.m_Source) || !m_StorageCompanies.HasComponent(item.m_Destination))
                    {
                        continue;
                    }

                    int validatedAmount = RevalidateTransferAmount(item);
                    if (validatedAmount == 0)
                    {
                        continue;
                    }

                    float weight = EconomyUtils.GetWeight(item.m_Resource, m_ResourcePrefabs, ref m_ResourceDatas);
                    bool requireCargoTransport = m_CargoTransportStations.HasComponent(item.m_Source) && m_OutsideConnections.HasComponent(item.m_Destination) && validatedAmount > 0;
                    bool isStationExcessToOC = m_CargoTransportStations.HasComponent(item.m_Source)
                        && m_OutsideConnections.HasComponent(item.m_Destination)
                        && validatedAmount > 0;
                    float num = HandleCargoPath(m_PathInfos[item.m_Source], m_Paths[item.m_Source], item.m_Resource, ref validatedAmount, weight, requireCargoTransport, isStationExcessToOC);
                    if (validatedAmount == 0)
                    {
                        continue;
                    }

                    DynamicBuffer<TradeCost> costs2 = m_TradeCosts[item.m_Source];
                    DynamicBuffer<TradeCost> costs3 = m_TradeCosts[item.m_Destination];
                    TradeCost tradeCost = EconomyUtils.GetTradeCost(item.m_Resource, costs2);
                    TradeCost tradeCost2 = EconomyUtils.GetTradeCost(item.m_Resource, costs3);
                    float num2 = num / (1f + (float)math.abs(validatedAmount));
                    if (validatedAmount > 0)
                    {
                        tradeCost.m_SellCost = math.lerp(tradeCost.m_SellCost, num2 + tradeCost2.m_SellCost, 0.5f);
                        tradeCost2.m_BuyCost = math.lerp(tradeCost2.m_BuyCost, num2 + tradeCost.m_BuyCost, 0.5f);
                    }
                    else
                    {
                        tradeCost.m_BuyCost = math.lerp(tradeCost.m_BuyCost, num2 + tradeCost2.m_BuyCost, 0.5f);
                        tradeCost2.m_SellCost = math.lerp(tradeCost2.m_SellCost, num2 + tradeCost.m_SellCost, 0.5f);
                    }

                    int num3 = Mathf.RoundToInt(kStorageProfit * num);
                    if (!m_OutsideConnections.HasComponent(item.m_Source))
                    {
                        EconomyUtils.SetTradeCost(item.m_Resource, tradeCost, costs2, keepLastTime: true);
                        if (m_Resources.HasBuffer(item.m_Source) && !m_CityServiceUpkeeps.HasComponent(item.m_Source))
                        {
                            EconomyUtils.AddResources(Resource.Money, num3, m_Resources[item.m_Source]);
                        }
                    }
                    else if (validatedAmount > 0)
                    {
                        EconomyUtils.SetTradeCost(item.m_Resource, tradeCost2, costs, keepLastTime: false, 0.1f, 0f);
                    }
                    else
                    {
                        EconomyUtils.SetTradeCost(item.m_Resource, tradeCost2, costs, keepLastTime: false, 0f, 0.1f);
                    }

                    if (!m_OutsideConnections.HasComponent(item.m_Destination))
                    {
                        EconomyUtils.SetTradeCost(item.m_Resource, tradeCost2, costs3, keepLastTime: true);
                        if (m_Resources.HasBuffer(item.m_Destination) && !m_CityServiceUpkeeps.HasComponent(item.m_Destination))
                        {
                            EconomyUtils.AddResources(Resource.Money, num3, m_Resources[item.m_Destination]);
                        }
                    }
                    else if (validatedAmount > 0)
                    {
                        EconomyUtils.SetTradeCost(item.m_Resource, tradeCost, costs, keepLastTime: false, 0f, 0.1f);
                    }
                    else
                    {
                        EconomyUtils.SetTradeCost(item.m_Resource, tradeCost, costs, keepLastTime: false, 0.1f, 0f);
                    }

                    Game.Companies.StorageCompany value = m_StorageCompanies[item.m_Source];
                    value.m_LastTradePartner = item.m_Destination;
                    m_StorageCompanies[item.m_Source] = value;
                    Game.Companies.StorageCompany value2 = m_StorageCompanies[item.m_Destination];
                    value2.m_LastTradePartner = item.m_Source;
                    m_StorageCompanies[item.m_Destination] = value2;

                    Entity seller = ((validatedAmount > 0) ? item.m_Source : item.m_Destination);
                    Entity buyer = ((validatedAmount > 0) ? item.m_Destination : item.m_Source);
                    if (m_CompanyStatistics.HasComponent(seller))
                    {
                        CompanyStatisticData sellerStats = m_CompanyStatistics[seller];
                        sellerStats.m_CurrentNumberOfCustomers++;
                        m_CompanyStatistics[seller] = sellerStats;
                    }
                    if (m_CompanyStatistics.HasComponent(buyer))
                    {
                        CompanyStatisticData buyerStats = m_CompanyStatistics[buyer];
                        buyerStats.m_CurrentCostOfBuyingResources += math.abs(num3);
                        m_CompanyStatistics[buyer] = buyerStats;
                    }
                }
            }
        }

        public static readonly float kStorageProfit = 0.01f;

        public static readonly float kMaxTransportUnitCost = 0.03f;

        private EntityQuery m_TransferGroup;

        private PathfindSetupSystem m_PathfindSetupSystem;

        private EndFrameBarrier m_EndFrameBarrier;

        private ResourceSystem m_ResourceSystem;

        private VehicleCapacitySystem m_VehicleCapacitySystem;

        private CitySystem m_CitySystem;

        private NativeQueue<StorageTransferEvent> m_TransferQueue;

        public override int GetUpdateInterval(SystemUpdatePhase phase)
        {
            return 16;
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_PathfindSetupSystem = World.GetOrCreateSystemManaged<PathfindSetupSystem>();
            m_EndFrameBarrier = World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_ResourceSystem = World.GetOrCreateSystemManaged<ResourceSystem>();
            m_VehicleCapacitySystem = World.GetOrCreateSystemManaged<VehicleCapacitySystem>();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_TransferQueue = new NativeQueue<StorageTransferEvent>(Allocator.Persistent);
            m_TransferGroup = SystemAPI.QueryBuilder()
                .WithAll<StorageTransfer, PrefabRef, Game.Economy.Resources, TripNeeded>()
                .WithNone<Deleted, Temp>()
                .Build();
            RequireForUpdate(m_TransferGroup);
        }

        protected override void OnDestroy()
        {
            m_TransferQueue.Dispose();
            base.OnDestroy();
        }

        public static int CalculateTransferableAmount(int original, int sourceAmount, int sourceCapacity, int targetAmount, int targetCapacity)
        {
            if (targetCapacity == 0 && sourceCapacity == 0)
            {
                return 0;
            }
            if (original > 0)
            {
                return math.min(math.max(0, targetCapacity - targetAmount), original);
            }
            return -math.min(math.max(0, sourceCapacity - sourceAmount), -original);
        }

        private static int GetStorageLimit(
            Entity entity,
            Entity prefab,
            ref ComponentLookup<StorageLimitData> limits,
            ref BufferLookup<InstalledUpgrade> installedUpgrades,
            ref ComponentLookup<PrefabRef> prefabs,
            ref ComponentLookup<PropertyRenter> properties,
            ref ComponentLookup<SpawnableBuildingData> spawnableDatas,
            ref ComponentLookup<BuildingData> buildingDatas,
            ref ComponentLookup<Game.Objects.OutsideConnection> outsideConnections,
            ref ComponentLookup<Game.Buildings.CargoTransportStation> cargoTransportStations)
        {
            StorageLimitData data = limits[prefab];
            if (installedUpgrades.HasBuffer(entity))
            {
                UpgradeUtils.CombineStats(ref data, installedUpgrades[entity], ref prefabs, ref limits);
            }
            if (properties.HasComponent(entity) && prefabs.HasComponent(properties[entity].m_Property))
            {
                Entity propertyPrefab = prefabs[properties[entity].m_Property].m_Prefab;
                bool hasSpawnable = spawnableDatas.HasComponent(propertyPrefab);
                return data.GetAdjustedLimitForWarehouse(
                    hasSpawnable ? spawnableDatas[propertyPrefab] : new SpawnableBuildingData { m_Level = 1 },
                    (hasSpawnable && buildingDatas.HasComponent(propertyPrefab)) ? buildingDatas[propertyPrefab] : new BuildingData { m_LotSize = new int2(1, 1) });
            }
            if (outsideConnections.HasComponent(entity) || cargoTransportStations.HasComponent(entity))
            {
                return data.m_Limit;
            }
            return 0;
        }

        private static long GetProjectedResourceStock(
            Entity entity,
            Resource resource,
            DynamicBuffer<Game.Economy.Resources> resources,
            ref ComponentLookup<Game.Vehicles.DeliveryTruck> deliveryTrucks,
            ref BufferLookup<GuestVehicle> guestVehicles,
            ref BufferLookup<LayoutElement> layoutElements,
            ref BufferLookup<StorageTransferRequest> storageTransferRequests)
        {
            long stock = EconomyUtils.GetResources(resource, resources);
            int buyingTrucks = VehicleUtils.GetAllBuyingResourcesTrucks(entity, resource, ref deliveryTrucks, ref guestVehicles, ref layoutElements);
            stock -= buyingTrucks;
            if (storageTransferRequests.HasBuffer(entity))
            {
                long pendingDelta = 0L;
                DynamicBuffer<StorageTransferRequest> requests = storageTransferRequests[entity];
                for (int i = 0; i < requests.Length; i++)
                {
                    StorageTransferRequest request = requests[i];
                    if (request.m_Resource == resource)
                    {
                        pendingDelta += (((request.m_Flags & StorageTransferFlags.Incoming) != 0) ? request.m_Amount : (-request.m_Amount));
                    }
                }
                stock += pendingDelta;
            }
            return stock;
        }

        private static int ResolveTransferAmount(
            int requestedAmount,
            int sourceAmount,
            int sourceCapacity,
            long projectedTargetStock,
            int targetCapacity,
            bool isOutsideConnection,
            bool isCargoStation)
        {
            if (requestedAmount == 0)
            {
                return 0;
            }

            if (requestedAmount > 0)
            {
                requestedAmount = math.min(requestedAmount, math.max(0, sourceAmount));
                if (requestedAmount == 0)
                {
                    return 0;
                }
            }

            if (isOutsideConnection)
            {
                if (requestedAmount < 0)
                {
                    if (projectedTargetStock <= 0L)
                    {
                        return 0;
                    }
                    int availableStock = (int)math.min(projectedTargetStock, (long)int.MaxValue);
                    int sourceFreeSpace = math.max(0, sourceCapacity - sourceAmount);
                    return -math.min(math.min(availableStock, sourceFreeSpace), math.abs(requestedAmount));
                }
                return requestedAmount;
            }

            if (isCargoStation)
            {
                if (requestedAmount < 0)
                {
                    if (projectedTargetStock <= 0L)
                    {
                        return 0;
                    }
                    int availableStock = (int)math.min(projectedTargetStock, (long)int.MaxValue);
                    int sourceFreeSpace = math.max(0, sourceCapacity - sourceAmount);
                    return -math.min(math.min(availableStock, sourceFreeSpace), math.abs(requestedAmount));
                }
                long stationFreeSpace = math.max(0L, (long)targetCapacity - math.max(0L, projectedTargetStock));
                return math.min((int)math.min(stationFreeSpace, (long)int.MaxValue), requestedAmount);
            }

            int clampedTargetStock = (int)math.clamp(projectedTargetStock, 0L, (long)int.MaxValue);
            return CalculateTransferableAmount(requestedAmount, sourceAmount, sourceCapacity, clampedTargetStock, targetCapacity);
        }

        protected override void OnUpdate()
        {
            JobHandle jobHandle = new TransferJob
            {
                m_EntityType = SystemAPI.GetEntityTypeHandle(),
                m_TransferType = SystemAPI.GetComponentTypeHandle<StorageTransfer>(true),
                m_PrefabType = SystemAPI.GetComponentTypeHandle<PrefabRef>(true),
                m_ResourceType = SystemAPI.GetBufferTypeHandle<Game.Economy.Resources>(true),
                m_PathInformation = SystemAPI.GetComponentLookup<PathInformation>(true),
                m_Properties = SystemAPI.GetComponentLookup<PropertyRenter>(true),
                m_OutsideConnections = SystemAPI.GetComponentLookup<Game.Objects.OutsideConnection>(true),
                m_Limits = SystemAPI.GetComponentLookup<StorageLimitData>(true),
                m_StorageCompanyDatas = SystemAPI.GetComponentLookup<StorageCompanyData>(true),
                m_Prefabs = SystemAPI.GetComponentLookup<PrefabRef>(true),
                m_Resources = SystemAPI.GetBufferLookup<Game.Economy.Resources>(true),
                m_InstalledUpgrades = SystemAPI.GetBufferLookup<InstalledUpgrade>(true),
                m_StorageTransferRequests = SystemAPI.GetBufferLookup<StorageTransferRequest>(true),
                m_ResourceDatas = SystemAPI.GetComponentLookup<ResourceData>(true),
                m_BuildingDatas = SystemAPI.GetComponentLookup<BuildingData>(true),
                m_SpawnableDatas = SystemAPI.GetComponentLookup<SpawnableBuildingData>(true),
                m_CargoTransportStations = SystemAPI.GetComponentLookup<Game.Buildings.CargoTransportStation>(true),
                m_GuestVehicles = SystemAPI.GetBufferLookup<GuestVehicle>(true),
                m_LayoutElements = SystemAPI.GetBufferLookup<LayoutElement>(true),
                m_DeliveryTrucks = SystemAPI.GetComponentLookup<Game.Vehicles.DeliveryTruck>(true),
                m_ResourcePrefabs = m_ResourceSystem.GetPrefabs(),
                m_PathfindQueue = m_PathfindSetupSystem.GetQueue(this, 64).AsParallelWriter(),
                m_TransferQueue = m_TransferQueue.AsParallelWriter(),
                m_DeliveryTruckSelectData = m_VehicleCapacitySystem.GetDeliveryTruckSelectData(),
                m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                m_RandomSeed = RandomSeed.Next()
            }.ScheduleParallel(m_TransferGroup, Dependency);
            m_EndFrameBarrier.AddJobHandleForProducer(jobHandle);
            m_PathfindSetupSystem.AddQueueWriter(jobHandle);

            JobHandle jobHandle2 = new HandleTransfersJob
            {
                m_TradeCosts = SystemAPI.GetBufferLookup<TradeCost>(),
                m_StorageCompanies = SystemAPI.GetComponentLookup<Game.Companies.StorageCompany>(),
                m_OwnerData = SystemAPI.GetComponentLookup<Owner>(true),
                m_SegmentData = SystemAPI.GetComponentLookup<Game.Routes.Segment>(true),
                m_ConnectedData = SystemAPI.GetComponentLookup<Connected>(true),
                m_CarLaneData = SystemAPI.GetComponentLookup<Game.Net.CarLane>(true),
                m_TrackLaneData = SystemAPI.GetComponentLookup<Game.Net.TrackLane>(true),
                m_PedestrianLaneData = SystemAPI.GetComponentLookup<Game.Net.PedestrianLane>(true),
                m_ConnectionLaneData = SystemAPI.GetComponentLookup<Game.Net.ConnectionLane>(true),
                m_Buildings = SystemAPI.GetComponentLookup<Building>(true),
                m_Renters = SystemAPI.GetBufferLookup<Renter>(true),
                m_RouteWaypoints = SystemAPI.GetBufferLookup<RouteWaypoint>(true),
                m_PathInfos = SystemAPI.GetComponentLookup<PathInformation>(true),
                m_Paths = SystemAPI.GetBufferLookup<PathElement>(true),
                m_Requests = SystemAPI.GetBufferLookup<StorageTransferRequest>(),
                m_Curves = SystemAPI.GetComponentLookup<Curve>(true),
                m_OutsideConnections = SystemAPI.GetComponentLookup<Game.Objects.OutsideConnection>(true),
                m_CityServiceUpkeeps = SystemAPI.GetComponentLookup<CityServiceUpkeep>(true),
                m_Limits = SystemAPI.GetComponentLookup<StorageLimitData>(true),
                m_StorageCompanyDatas = SystemAPI.GetComponentLookup<StorageCompanyData>(true),
                m_Prefabs = SystemAPI.GetComponentLookup<PrefabRef>(true),
                m_InstalledUpgrades = SystemAPI.GetBufferLookup<InstalledUpgrade>(true),
                m_Properties = SystemAPI.GetComponentLookup<PropertyRenter>(true),
                m_SpawnableDatas = SystemAPI.GetComponentLookup<SpawnableBuildingData>(true),
                m_BuildingDatas = SystemAPI.GetComponentLookup<BuildingData>(true),
                m_CargoTransportStations = SystemAPI.GetComponentLookup<Game.Buildings.CargoTransportStation>(true),
                m_DeliveryTrucks = SystemAPI.GetComponentLookup<Game.Vehicles.DeliveryTruck>(true),
                m_GuestVehicles = SystemAPI.GetBufferLookup<GuestVehicle>(true),
                m_LayoutElements = SystemAPI.GetBufferLookup<LayoutElement>(true),
                m_Resources = SystemAPI.GetBufferLookup<Game.Economy.Resources>(),
                m_ResourcePrefabs = m_ResourceSystem.GetPrefabs(),
                m_ResourceDatas = SystemAPI.GetComponentLookup<ResourceData>(true),
                m_CompanyStatistics = SystemAPI.GetComponentLookup<CompanyStatisticData>(),
                m_TransferQueue = m_TransferQueue,
                m_City = m_CitySystem.City
            }.Schedule(jobHandle);
            m_ResourceSystem.AddPrefabsReader(jobHandle2);
            Dependency = jobHandle2;
        }
    }
}