using Colossal.Serialization.Entities;
using Game;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Objects;
using Game.Prefabs;
using Game.Routes;
using Game.Serialization;
using Game.Simulation;
using Game.Vehicles;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace VirtualGoodsFix.Systems
{
    public partial class VGFStorageCompanySystem : GameSystemBase, IPostDeserialize
    {
        [BurstCompile]
        private struct StorageJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

            [ReadOnly]
            public BufferTypeHandle<Resources> m_CompanyResourceType;

            [ReadOnly]
            public ComponentTypeHandle<PrefabRef> m_PrefabType;

            [ReadOnly]
            public ComponentTypeHandle<PropertyRenter> m_PropertyRenterType;

            public BufferTypeHandle<TradeCost> m_TradeCostType;

            [ReadOnly]
            public ComponentLookup<StorageLimitData> m_Limits;

            [ReadOnly]
            public ComponentLookup<StorageCompanyData> m_StorageCompanyDatas;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_Prefabs;

            [ReadOnly]
            public ComponentLookup<SpawnableBuildingData> m_SpawnableBuildingDatas;

            [ReadOnly]
            public ComponentLookup<BuildingData> m_BuildingDatas;

            [ReadOnly]
            public ComponentLookup<Game.Companies.StorageCompany> m_StorageCompanies;

            [ReadOnly]
            public BufferLookup<OwnedVehicle> m_OwnedVehicles;

            public BufferLookup<StorageTransferRequest> m_StorageTransferRequests;

            [ReadOnly]
            public ComponentLookup<Game.Vehicles.DeliveryTruck> m_Trucks;

            [ReadOnly]
            public ComponentLookup<Target> m_Targets;

            [ReadOnly]
            public BufferLookup<LayoutElement> m_LayoutElements;

            [ReadOnly]
            public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            [ReadOnly]
            public ComponentLookup<Game.Buildings.CargoTransportStation> m_CargoTransportStations;

            [ReadOnly]
            public BufferLookup<GuestVehicle> m_GuestVehicles;

            public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

            public uint m_UpdateFrameIndex;

            [ReadOnly]
            public DeliveryTruckSelectData m_DeliveryTruckSelectData;

            public uint m_SimulationFrame;

            public RandomSeed m_RandomSeed;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                if (chunk.GetSharedComponent(m_UpdateFrameType).m_Index != m_UpdateFrameIndex)
                {
                    return;
                }
                Random random = m_RandomSeed.GetRandom(unfilteredChunkIndex);
                NativeArray<Entity> nativeArray = chunk.GetNativeArray(m_EntityType);
                NativeArray<PrefabRef> nativeArray2 = chunk.GetNativeArray(ref m_PrefabType);
                NativeArray<PropertyRenter> nativeArray3 = chunk.GetNativeArray(ref m_PropertyRenterType);
                BufferAccessor<Resources> bufferAccessor = chunk.GetBufferAccessor(ref m_CompanyResourceType);
                BufferAccessor<TradeCost> bufferAccessor2 = chunk.GetBufferAccessor(ref m_TradeCostType);
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity entity = nativeArray[i];
                    if (m_Prefabs.HasComponent(nativeArray3[i].m_Property))
                    {
                        DynamicBuffer<Resources> resourceBuffer = bufferAccessor[i];
                        DynamicBuffer<TradeCost> tradeCosts = bufferAccessor2[i];
                        Entity prefab = nativeArray2[i].m_Prefab;
                        StorageLimitData limitData = m_Limits[prefab];
                        StorageCompanyData storageCompanyData = m_StorageCompanyDatas[prefab];
                        Entity prefab2 = m_Prefabs[nativeArray3[i].m_Property].m_Prefab;
                        SpawnableBuildingData spawnableData = (m_SpawnableBuildingDatas.HasComponent(prefab2) ? m_SpawnableBuildingDatas[prefab2] : new SpawnableBuildingData
                        {
                            m_Level = 1
                        });
                        BuildingData buildingData = (m_BuildingDatas.HasComponent(prefab2) ? m_BuildingDatas[prefab2] : new BuildingData
                        {
                            m_LotSize = new int2(1, 1)
                        });
                        if (!m_GuestVehicles.HasBuffer(entity))
                        {
                            m_CommandBuffer.AddBuffer<GuestVehicle>(unfilteredChunkIndex, entity);
                        }
                        ProcessStorage(unfilteredChunkIndex, entity, nativeArray3[i].m_Property, storageCompanyData.m_StoredResources, storageCompanyData, resourceBuffer, m_StorageTransferRequests[entity], limitData, spawnableData, buildingData, m_DeliveryTruckSelectData, m_SimulationFrame, tradeCosts, m_CommandBuffer, station: false, hasConnectedRoute: false, allowImport: true, 0, ref random, ref m_StorageCompanies, ref m_OwnedVehicles, ref m_StorageTransferRequests, ref m_Trucks, ref m_Targets, ref m_LayoutElements, ref m_PropertyRenters, ref m_OutsideConnections, ref m_CargoTransportStations);
                    }
                    else
                    {
                        m_CommandBuffer.AddComponent<Deleted>(unfilteredChunkIndex, entity);
                    }
                }
            }
        }

        [BurstCompile]
        private struct StationStorageJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public BufferTypeHandle<Resources> m_CompanyResourceType;

            [ReadOnly]
            public ComponentTypeHandle<PrefabRef> m_PrefabType;

            [ReadOnly]
            public BufferTypeHandle<InstalledUpgrade> m_InstalledUpgradeType;

            public BufferTypeHandle<TradeCost> m_TradeCostType;

            [ReadOnly]
            public ComponentLookup<StorageLimitData> m_Limits;

            [ReadOnly]
            public ComponentLookup<StorageCompanyData> m_StorageCompanyDatas;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_PrefabRefData;

            [ReadOnly]
            public ComponentLookup<Game.Companies.StorageCompany> m_StorageCompanies;

            [ReadOnly]
            public BufferLookup<OwnedVehicle> m_OwnedVehicles;

            public BufferLookup<StorageTransferRequest> m_StorageTransferRequests;

            public BufferLookup<TripNeeded> m_TripNeededsBuffers;

            [ReadOnly]
            public ComponentLookup<Game.Vehicles.DeliveryTruck> m_Trucks;

            [ReadOnly]
            public ComponentLookup<Target> m_Targets;

            [ReadOnly]
            public BufferLookup<LayoutElement> m_LayoutElements;

            [ReadOnly]
            public BufferLookup<Game.Objects.SubObject> m_SubObjectBuffers;

            [ReadOnly]
            public ComponentLookup<TransportLineData> m_TransportLineData;

            [ReadOnly]
            public BufferLookup<ConnectedRoute> m_ConnectedRouteBuffers;

            [ReadOnly]
            public ComponentLookup<Owner> m_Owners;

            [ReadOnly]
            public BufferLookup<RouteVehicle> m_RouteVehicles;

            [ReadOnly]
            public BufferLookup<Resources> m_ResourceBuffers;

            [ReadOnly]
            public ComponentLookup<Connected> m_Connecteds;

            [ReadOnly]
            public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            [ReadOnly]
            public ComponentLookup<Building> m_Buildings;

            [ReadOnly]
            public ComponentLookup<Game.Vehicles.CargoTransport> m_CargoTransports;

            [ReadOnly]
            public BufferLookup<RouteWaypoint> m_RouteWaypointBufs;

            [ReadOnly]
            public ComponentLookup<CurrentRoute> m_CurrentRoutes;

            [ReadOnly]
            public ComponentLookup<Game.Buildings.CargoTransportStation> m_CargoTransportStations;

            [ReadOnly]
            public ComponentLookup<Waypoint> m_Waypoints;

            public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

            [ReadOnly]
            public DeliveryTruckSelectData m_DeliveryTruckSelectData;

            public uint m_SimulationFrame;

            public RandomSeed m_RandomSeed;

            public int m_UpdateInterval;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Random random = m_RandomSeed.GetRandom(unfilteredChunkIndex);
                NativeArray<Entity> nativeArray = chunk.GetNativeArray(m_EntityType);
                NativeArray<PrefabRef> nativeArray2 = chunk.GetNativeArray(ref m_PrefabType);
                BufferAccessor<Resources> bufferAccessor = chunk.GetBufferAccessor(ref m_CompanyResourceType);
                BufferAccessor<TradeCost> bufferAccessor2 = chunk.GetBufferAccessor(ref m_TradeCostType);
                BufferAccessor<InstalledUpgrade> bufferAccessor3 = chunk.GetBufferAccessor(ref m_InstalledUpgradeType);
                Resource resource = EconomyUtils.GetResource((int)(m_SimulationFrame / m_UpdateInterval) % EconomyUtils.ResourceCount);
                for (int i = 0; i < chunk.Count; i++)
                {
                    int incomingAmount = 0;
                    Entity entity = nativeArray[i];
                    DynamicBuffer<Resources> resourceBuffer = bufferAccessor[i];
                    Entity prefab = nativeArray2[i].m_Prefab;
                    StorageLimitData data = m_Limits[prefab];
                    StorageCompanyData data2 = m_StorageCompanyDatas[prefab];
                    DynamicBuffer<TradeCost> tradeCosts = bufferAccessor2[i];
                    if (bufferAccessor3.Length != 0)
                    {
                        UpgradeUtils.CombineStats(ref data, bufferAccessor3[i], ref m_PrefabRefData, ref m_Limits);
                        UpgradeUtils.CombineStats(ref data2, bufferAccessor3[i], ref m_PrefabRefData, ref m_StorageCompanyDatas);
                    }
                    bool hasConnectedRoute = false;
                    CheckConnectedRoute(entity, resource, ref hasConnectedRoute, ref incomingAmount, entity);
                    if (m_Buildings.HasComponent(entity) && BuildingUtils.CheckOption(m_Buildings[entity], BuildingOption.Inactive))
                    {
                        if (m_TripNeededsBuffers.HasBuffer(entity))
                        {
                            m_TripNeededsBuffers[entity].Clear();
                        }
                        if (m_StorageTransferRequests.HasBuffer(entity))
                        {
                            m_StorageTransferRequests[entity].Clear();
                        }
                        continue;
                    }

                    DynamicBuffer<StorageTransferRequest> requests = m_StorageTransferRequests[entity];
                    int resourceCount = EconomyUtils.CountResources(data2.m_StoredResources);
                    if (resourceCount == 0)
                    {
                        continue;
                    }

                    int totalLimit = data.m_Limit;
                    int perResourceCapacity = totalLimit / resourceCount;

                    long totalStored = 0L;
                    Resource worstExcessResource = Resource.NoResource;
                    long largestExcess = 0L;
                    int triggerThreshold = (int)(perResourceCapacity * kStationExcessExportTriggerRatio);
                    int targetStock = (int)(perResourceCapacity * kStationTargetBalanceRatio);

                    for (int r = 0; r < resourceBuffer.Length; r++)
                    {
                        Resources entry = resourceBuffer[r];
                        if (entry.m_Resource == Resource.Money || (data2.m_StoredResources & entry.m_Resource) == Resource.NoResource)
                        {
                            continue;
                        }

                        int amount = math.max(0, entry.m_Amount);
                        totalStored += amount;

                        if (!hasConnectedRoute || perResourceCapacity <= 0 || amount <= triggerThreshold)
                        {
                            continue;
                        }

                        TradeCost resTradeCost = EconomyUtils.GetTradeCost(entry.m_Resource, tradeCosts);
                        if (m_SimulationFrame - resTradeCost.m_LastTransferRequestTime < kTransferCooldown && resTradeCost.m_LastTransferRequestTime != 0L)
                        {
                            continue;
                        }

                        int candidateIncomingAmount = 0;
                        bool dummyHasRoute = false;
                        CheckConnectedRoute(entity, entry.m_Resource, ref dummyHasRoute, ref candidateIncomingAmount, entity);

                        long projectedResourceStock = ReconcileResourceRequests(entity, entity, entry.m_Resource, amount, requests, station: true, candidateIncomingAmount, ref m_StorageCompanies, ref m_OwnedVehicles, ref m_StorageTransferRequests, ref m_Trucks, ref m_Targets, ref m_LayoutElements, ref m_PropertyRenters, ref m_OutsideConnections, ref m_CargoTransportStations);

                        //long inFlightOutgoing = 0L;
                        //for (int q = 0; q < requests.Length; q++)
                        //{
                        //    StorageTransferRequest req = requests[q];
                        //    if (req.m_Resource == entry.m_Resource && (req.m_Flags & StorageTransferFlags.Incoming) == 0)
                        //    {
                        //        inFlightOutgoing += req.m_Amount;
                        //    }
                        //}

                        //if (projectedResourceStock <= triggerThreshold || kMaxStationInFlightExportPerResource - inFlightOutgoing < kStationMinimalTransferAmount)
                        //{
                        //    continue;
                        //}

                        if (projectedResourceStock <= triggerThreshold)
                        {
                            continue;
                        }

                        long excess = projectedResourceStock - targetStock;
                        if (excess > largestExcess)
                        {
                            largestExcess = excess;
                            worstExcessResource = entry.m_Resource;
                            //bestProjectedStock = projectedResourceStock;
                            //bestInFlightOutgoing = inFlightOutgoing;
                        }
                    }

                    if (hasConnectedRoute && worstExcessResource != Resource.NoResource && largestExcess > 0)
                    {
                        //long remainingExportHeadroom = kMaxStationInFlightExportPerResource - bestInFlightOutgoing;

                        //if (bestProjectedStock > triggerThreshold && largestExcess >= kStationMinimalTransferAmount && remainingExportHeadroom >= kStationMinimalTransferAmount)
                        //{
                            //int exportAmount = (int)math.min(math.min(largestExcess, remainingExportHeadroom), (long)int.MaxValue);
                            int exportAmount = (int)math.min(largestExcess, (long)int.MaxValue);
                            m_CommandBuffer.AddComponent(unfilteredChunkIndex, entity, new StorageTransfer
                            {
                                m_Resource = worstExcessResource,
                                m_Amount = exportAmount
                            });

                            TradeCost worstTradeCost = EconomyUtils.GetTradeCost(worstExcessResource, tradeCosts);
                            worstTradeCost.m_LastTransferRequestTime = m_SimulationFrame;
                            EconomyUtils.SetTradeCost(worstExcessResource, worstTradeCost, tradeCosts, keepLastTime: false);
                            continue;
                        //}
                    }

                    bool allowImport = totalStored < totalLimit;
                    ProcessStorage(unfilteredChunkIndex, entity, entity, resource, data2, resourceBuffer, requests, data, new SpawnableBuildingData
                    {
                        m_Level = 1
                    }, new BuildingData
                    {
                        m_LotSize = new int2(1, 1)
                    }, m_DeliveryTruckSelectData, m_SimulationFrame, tradeCosts, m_CommandBuffer, station: true, hasConnectedRoute, allowImport, incomingAmount, ref random, ref m_StorageCompanies, ref m_OwnedVehicles, ref m_StorageTransferRequests, ref m_Trucks, ref m_Targets, ref m_LayoutElements, ref m_PropertyRenters, ref m_OutsideConnections, ref m_CargoTransportStations);
                }
            }

            private void CheckConnectedRoute(Entity entity, Resource resource, ref bool hasConnectedRoute, ref int incomingAmount, Entity stationEntity)
            {
                if (m_ConnectedRouteBuffers.TryGetBuffer(entity, out var bufferData))
                {
                    for (int i = 0; i < bufferData.Length; i++)
                    {
                        Entity waypoint = bufferData[i].m_Waypoint;
                        if (!m_Owners.HasComponent(waypoint))
                        {
                            continue;
                        }
                        Entity owner = m_Owners[waypoint].m_Owner;
                        if (!m_RouteVehicles.HasBuffer(owner) || !m_PrefabRefData.HasComponent(owner) || !m_TransportLineData.HasComponent(m_PrefabRefData[owner].m_Prefab) || !m_TransportLineData[m_PrefabRefData[owner].m_Prefab].m_CargoTransport)
                        {
                            continue;
                        }
                        hasConnectedRoute = true;
                        DynamicBuffer<RouteVehicle> dynamicBuffer = m_RouteVehicles[owner];
                        for (int j = 0; j < dynamicBuffer.Length; j++)
                        {
                            Entity vehicle = dynamicBuffer[j].m_Vehicle;
                            if (!m_Targets.HasComponent(vehicle) || !m_ResourceBuffers.HasBuffer(vehicle))
                            {
                                continue;
                            }
                            bool flag = false;
                            Entity entity2 = m_Targets[vehicle].m_Target;
                            if (m_Connecteds.HasComponent(entity2))
                            {
                                entity2 = m_Connecteds[entity2].m_Connected;
                            }
                            Owner componentData;
                            while (m_Owners.TryGetComponent(entity2, out componentData))
                            {
                                entity2 = componentData.m_Owner;
                            }
                            Game.Vehicles.CargoTransport componentData2;
                            if (entity2 == stationEntity)
                            {
                                flag = true;
                            }
                            else if (m_CargoTransports.TryGetComponent(vehicle, out componentData2) && (componentData2.m_State & CargoTransportFlags.Boarding) != 0 && m_CurrentRoutes.HasComponent(vehicle))
                            {
                                Entity route = m_CurrentRoutes[vehicle].m_Route;
                                DynamicBuffer<RouteWaypoint> dynamicBuffer2 = m_RouteWaypointBufs[route];
                                int num = m_Waypoints[m_Targets[vehicle].m_Target].m_Index + 1;
                                num = math.select(num, 0, num >= dynamicBuffer2.Length);
                                Entity entity3 = dynamicBuffer2[num].m_Waypoint;
                                if (m_Connecteds.HasComponent(entity3))
                                {
                                    entity3 = m_Connecteds[entity3].m_Connected;
                                }
                                Owner componentData3;
                                while (m_Owners.TryGetComponent(entity3, out componentData3))
                                {
                                    entity3 = componentData3.m_Owner;
                                }
                                if (entity3 == stationEntity)
                                {
                                    flag = true;
                                }
                            }
                            if (!flag)
                            {
                                continue;
                            }
                            DynamicBuffer<Resources> resources = m_ResourceBuffers[vehicle];
                            incomingAmount += EconomyUtils.GetResources(resource, resources);
                            if (!m_LayoutElements.HasBuffer(vehicle))
                            {
                                continue;
                            }
                            DynamicBuffer<LayoutElement> dynamicBuffer3 = m_LayoutElements[vehicle];
                            for (int k = 0; k < dynamicBuffer3.Length; k++)
                            {
                                Entity vehicle2 = dynamicBuffer3[k].m_Vehicle;
                                if (m_ResourceBuffers.HasBuffer(vehicle2))
                                {
                                    resources = m_ResourceBuffers[vehicle2];
                                    incomingAmount += EconomyUtils.GetResources(resource, resources);
                                }
                            }
                        }
                    }
                }
                if (m_SubObjectBuffers.TryGetBuffer(entity, out var bufferData2))
                {
                    for (int l = 0; l < bufferData2.Length; l++)
                    {
                        CheckConnectedRoute(bufferData2[l].m_SubObject, resource, ref hasConnectedRoute, ref incomingAmount, stationEntity);
                    }
                }
            }
        }

        [BurstCompile]
        private struct OCStationStorageJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public BufferTypeHandle<Resources> m_CompanyResourceType;

            [ReadOnly]
            public ComponentTypeHandle<PrefabRef> m_PrefabType;

            public BufferTypeHandle<TradeCost> m_TradeCostType;

            [ReadOnly]
            public ComponentLookup<StorageLimitData> m_Limits;

            [ReadOnly]
            public ComponentLookup<StorageCompanyData> m_StorageCompanyDatas;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_PrefabRefData;

            [ReadOnly]
            public ComponentLookup<Game.Companies.StorageCompany> m_StorageCompanies;

            public BufferLookup<StorageTransferRequest> m_StorageTransferRequests;

            [ReadOnly]
            public ComponentLookup<Target> m_Targets;

            [ReadOnly]
            public BufferLookup<LayoutElement> m_LayoutElements;

            [ReadOnly]
            public BufferLookup<Game.Objects.SubObject> m_SubObjectBuffers;

            [ReadOnly]
            public ComponentLookup<TransportLineData> m_TransportLineData;

            [ReadOnly]
            public BufferLookup<ConnectedRoute> m_ConnectedRouteBuffers;

            [ReadOnly]
            public ComponentLookup<Owner> m_Owners;

            [ReadOnly]
            public BufferLookup<RouteVehicle> m_RouteVehicles;

            [ReadOnly]
            public BufferLookup<Resources> m_ResourceBuffers;

            [ReadOnly]
            public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

            [ReadOnly]
            public ComponentLookup<Connected> m_Connecteds;

            [ReadOnly]
            public BufferLookup<RouteWaypoint> m_RouteWaypoints;

            public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

            public uint m_SimulationFrame;

            public RandomSeed m_RandomSeed;

            public int m_UpdateInterval;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Random random = m_RandomSeed.GetRandom(unfilteredChunkIndex);
                NativeArray<Entity> nativeArray = chunk.GetNativeArray(m_EntityType);
                NativeArray<PrefabRef> nativeArray2 = chunk.GetNativeArray(ref m_PrefabType);
                BufferAccessor<Resources> bufferAccessor = chunk.GetBufferAccessor(ref m_CompanyResourceType);
                BufferAccessor<TradeCost> bufferAccessor2 = chunk.GetBufferAccessor(ref m_TradeCostType);
                Resource resource = EconomyUtils.GetResource((int)(m_SimulationFrame / m_UpdateInterval) % EconomyUtils.ResourceCount);
                for (int i = 0; i < chunk.Count; i++)
                {
                    int incomingAmount = 0;
                    Entity entity = nativeArray[i];
                    DynamicBuffer<Resources> resourceBuffer = bufferAccessor[i];
                    Entity prefab = nativeArray2[i].m_Prefab;
                    StorageLimitData limitData = m_Limits[prefab];
                    StorageCompanyData storageCompanyData = m_StorageCompanyDatas[prefab];
                    DynamicBuffer<TradeCost> tradeCosts = bufferAccessor2[i];
                    if (!m_StorageTransferRequests.HasBuffer(entity))
                    {
                        continue;
                    }
                    bool hasConnectedRoute = false;
                    CheckConnectedRoute(entity, resource, ref hasConnectedRoute, ref incomingAmount);
                    bool flag = false;
                    bool flag2 = false;
                    if (hasConnectedRoute && m_ConnectedRouteBuffers.HasBuffer(entity))
                    {
                        flag = CheckIfOCIsBeforeOrAfterStation(checkBefore: true, m_ConnectedRouteBuffers[entity], ref m_RouteWaypoints, ref m_Connecteds, ref m_OutsideConnections);
                        flag2 = CheckIfOCIsBeforeOrAfterStation(checkBefore: false, m_ConnectedRouteBuffers[entity], ref m_RouteWaypoints, ref m_Connecteds, ref m_OutsideConnections);
                    }
                    bool canCreateTransfer = hasConnectedRoute && (!flag || !flag2);
                    OCProcessStorage(unfilteredChunkIndex, canCreateTransfer && flag, canCreateTransfer && flag2, entity, entity, resource, storageCompanyData, resourceBuffer, m_StorageTransferRequests[entity], limitData, m_SimulationFrame, tradeCosts, m_CommandBuffer, incomingAmount, ref random, ref m_StorageCompanies, ref m_StorageTransferRequests);
                }
            }

            private bool OCProcessStorage(int chunkIndex, bool isBeforeStation, bool isAfterStation, Entity company, Entity building, Resource resource, StorageCompanyData storageCompanyData, DynamicBuffer<Resources> resourceBuffer, DynamicBuffer<StorageTransferRequest> requests, StorageLimitData limitData, uint simulationFrame, DynamicBuffer<TradeCost> tradeCosts, EntityCommandBuffer.ParallelWriter commandBuffer, int incomingAmount, ref Random random, ref ComponentLookup<Game.Companies.StorageCompany> storageCompanies, ref BufferLookup<StorageTransferRequest> storageTransferRequests)
            {
                bool flag = false;
                int num = EconomyUtils.CountResources(storageCompanyData.m_StoredResources);
                int num2 = ((num == 0) ? limitData.m_Limit : (limitData.m_Limit / 2 / num));
                if ((storageCompanyData.m_StoredResources & resource) != Resource.NoResource)
                {
                    int resources = EconomyUtils.GetResources(resource, resourceBuffer);
                    int num3 = resources;
                    for (int i = 0; i < requests.Length; i++)
                    {
                        StorageTransferRequest value = requests[i];
                        if (value.m_Resource != resource)
                        {
                            continue;
                        }
                        if (!storageCompanies.HasComponent(value.m_Target) || !storageTransferRequests.HasBuffer(value.m_Target))
                        {
                            requests.RemoveAtSwapBack(i);
                            i--;
                            continue;
                        }
                        bool flag2 = (value.m_Flags & StorageTransferFlags.Incoming) != 0;
                        if (flag2)
                        {
                            int num4 = 0;
                            DynamicBuffer<StorageTransferRequest> dynamicBuffer = storageTransferRequests[value.m_Target];
                            for (int j = 0; j < dynamicBuffer.Length; j++)
                            {
                                StorageTransferRequest storageTransferRequest = dynamicBuffer[j];
                                if ((storageTransferRequest.m_Target == company || storageTransferRequest.m_Target == building) && storageTransferRequest.m_Resource == resource && (storageTransferRequest.m_Flags & StorageTransferFlags.Incoming) == 0)
                                {
                                    num4 += storageTransferRequest.m_Amount;
                                }
                            }
                            int num5 = 0;
                            if (num4 < value.m_Amount && incomingAmount > 0)
                            {
                                int num6 = math.min(value.m_Amount - num4, incomingAmount);
                                num5 += num6;
                                incomingAmount -= num6;
                            }
                            if (num5 + num4 == 0)
                            {
                                requests.RemoveAtSwapBack(i);
                                i--;
                                continue;
                            }
                            if (num5 + num4 < value.m_Amount)
                            {
                                value.m_Amount = num5 + num4;
                                requests[i] = value;
                            }
                        }
                        else
                        {
                            int num7 = 0;
                            DynamicBuffer<StorageTransferRequest> dynamicBuffer2 = storageTransferRequests[value.m_Target];
                            for (int k = 0; k < dynamicBuffer2.Length; k++)
                            {
                                StorageTransferRequest storageTransferRequest2 = dynamicBuffer2[k];
                                if ((storageTransferRequest2.m_Target == company || storageTransferRequest2.m_Target == building) && storageTransferRequest2.m_Resource == resource && (storageTransferRequest2.m_Flags & StorageTransferFlags.Incoming) != 0)
                                {
                                    num7 += storageTransferRequest2.m_Amount;
                                }
                            }
                            if (num7 == 0)
                            {
                                requests.RemoveAtSwapBack(i);
                                i--;
                                continue;
                            }
                            if (num7 < value.m_Amount)
                            {
                                value.m_Amount = num7;
                                requests[i] = value;
                            }
                        }
                        num3 += (flag2 ? value.m_Amount : (-value.m_Amount));
                    }
                    TradeCost tradeCost = EconomyUtils.GetTradeCost(resource, tradeCosts);
                    long lastTradeRequestTime = EconomyUtils.GetLastTradeRequestTime(tradeCosts);
                    if (tradeCost.m_LastTransferRequestTime == 0L)
                    {
                        tradeCost.m_LastTransferRequestTime = simulationFrame - kTransferCooldown / 2;
                        EconomyUtils.SetTradeCost(resource, tradeCost, tradeCosts, keepLastTime: false);
                    }
                    if (simulationFrame - lastTradeRequestTime >= kTransferCooldown + random.NextInt(storageCompanyData.m_TransportInterval.x, storageCompanyData.m_TransportInterval.y) || tradeCost.m_LastTransferRequestTime == 0L)
                    {
                        if ((resources > num2 && num3 > num2) & isBeforeStation)
                        {
                            int x = resources - num2;
                            x = math.max(x, kStationMinimalTransferAmount);
                            commandBuffer.AddComponent(chunkIndex, company, new StorageTransfer
                            {
                                m_Resource = resource,
                                m_Amount = x
                            });
                            tradeCost.m_LastTransferRequestTime = simulationFrame;
                            EconomyUtils.SetTradeCost(resource, tradeCost, tradeCosts, keepLastTime: false);
                            flag = true;
                        }
                        else if ((resources < num2 && num3 < num2) & isAfterStation)
                        {
                            StorageTransfer component = new StorageTransfer
                            {
                                m_Resource = resource
                            };
                            int x2 = num2 - resources;
                            x2 = math.max(x2, kStationMinimalTransferAmount);
                            component.m_Amount = -x2;
                            commandBuffer.AddComponent(chunkIndex, company, component);
                            tradeCost.m_LastTransferRequestTime = simulationFrame;
                            flag = true;
                        }
                        if (random.NextInt(kCostFadeProbability) == 0)
                        {
                            tradeCost.m_BuyCost *= 0.99f;
                            tradeCost.m_SellCost *= 0.99f;
                            if (!flag)
                            {
                                EconomyUtils.SetTradeCost(resource, tradeCost, tradeCosts, keepLastTime: false);
                            }
                        }
                        if (flag)
                        {
                            EconomyUtils.SetTradeCost(resource, tradeCost, tradeCosts, keepLastTime: false);
                        }
                    }
                }
                return flag;
            }

            private void CheckConnectedRoute(Entity entity, Resource resource, ref bool hasConnectedRoute, ref int incomingAmount)
            {
                if (m_ConnectedRouteBuffers.TryGetBuffer(entity, out var bufferData))
                {
                    for (int i = 0; i < bufferData.Length; i++)
                    {
                        Entity waypoint = bufferData[i].m_Waypoint;
                        if (!m_Owners.HasComponent(waypoint))
                        {
                            continue;
                        }
                        Entity owner = m_Owners[waypoint].m_Owner;
                        if (!m_RouteVehicles.HasBuffer(owner) || !m_PrefabRefData.HasComponent(owner) || !m_TransportLineData.HasComponent(m_PrefabRefData[owner].m_Prefab) || !m_TransportLineData[m_PrefabRefData[owner].m_Prefab].m_CargoTransport)
                        {
                            continue;
                        }
                        hasConnectedRoute = true;
                        DynamicBuffer<RouteVehicle> dynamicBuffer = m_RouteVehicles[owner];
                        for (int j = 0; j < dynamicBuffer.Length; j++)
                        {
                            Entity vehicle = dynamicBuffer[j].m_Vehicle;
                            if (!m_Targets.HasComponent(vehicle) || !m_ResourceBuffers.HasBuffer(vehicle))
                            {
                                continue;
                            }
                            Entity entity2 = m_Targets[vehicle].m_Target;
                            if (m_Connecteds.HasComponent(entity2))
                            {
                                entity2 = m_Connecteds[entity2].m_Connected;
                            }
                            if (m_Owners.HasComponent(entity2))
                            {
                                entity2 = m_Owners[entity2].m_Owner;
                            }
                            if (!(entity2 == entity))
                            {
                                continue;
                            }
                            DynamicBuffer<Resources> resources = m_ResourceBuffers[vehicle];
                            incomingAmount += EconomyUtils.GetResources(resource, resources);
                            if (!m_LayoutElements.HasBuffer(vehicle))
                            {
                                continue;
                            }
                            DynamicBuffer<LayoutElement> dynamicBuffer2 = m_LayoutElements[vehicle];
                            for (int k = 0; k < dynamicBuffer2.Length; k++)
                            {
                                Entity vehicle2 = dynamicBuffer2[k].m_Vehicle;
                                if (m_ResourceBuffers.HasBuffer(vehicle2))
                                {
                                    resources = m_ResourceBuffers[vehicle2];
                                    incomingAmount += EconomyUtils.GetResources(resource, resources);
                                }
                            }
                        }
                    }
                }
                if (m_SubObjectBuffers.TryGetBuffer(entity, out var bufferData2))
                {
                    for (int l = 0; l < bufferData2.Length; l++)
                    {
                        CheckConnectedRoute(bufferData2[l].m_SubObject, resource, ref hasConnectedRoute, ref incomingAmount);
                    }
                }
            }

            private bool CheckIfOCIsBeforeOrAfterStation(bool checkBefore, DynamicBuffer<ConnectedRoute> connectedRoutes, ref BufferLookup<RouteWaypoint> routeWaypoints, ref ComponentLookup<Connected> connects, ref ComponentLookup<Game.Objects.OutsideConnection> outsideConnections)
            {
                for (int r = 0; r < connectedRoutes.Length; r++)
                {
                    Entity waypoint = connectedRoutes[r].m_Waypoint;
                    if (!m_Owners.HasComponent(waypoint))
                    {
                        continue;
                    }
                    Entity owner = m_Owners[waypoint].m_Owner;
                    if (!routeWaypoints.TryGetBuffer(owner, out var bufferData))
                    {
                        continue;
                    }
                    for (int i = 0; i < bufferData.Length; i++)
                    {
                        if (bufferData[i].m_Waypoint == waypoint)
                        {
                            int num = ((!checkBefore) ? 1 : (-1));
                            int index = (i + num + bufferData.Length) % bufferData.Length;
                            Entity waypoint2 = bufferData[index].m_Waypoint;
                            if (connects.TryGetComponent(waypoint2, out var componentData) && !outsideConnections.HasComponent(componentData.m_Connected))
                            {
                                return true;
                            }
                            break;
                        }
                    }
                }
                return false;
            }
        }

        private static readonly int kTransferCooldown = 400;

        private static readonly int kCostFadeProbability = 256;

        private static readonly float kMaxTransportUnitCost = 0.03f;

        private static readonly float kStationExcessExportTriggerRatio = 1.0f;

        private static readonly float kStationTargetBalanceRatio = 1.0f;

        //private static readonly long kMaxStationInFlightExportPerResource = 500000L;

        public static readonly int kStorageLowStockAmount = 25000;

        public static readonly int kStationLowStockAmount = 100000;

        public static readonly int kStorageExportStartAmount = 100000;

        public static readonly int kStationExportStartAmount = 200000;

        private static readonly int kStorageMinimalTransferAmount = 10000;

        private static readonly int kStationMinimalTransferAmount = 30000;

        private SimulationSystem m_SimulationSystem;

        private VehicleCapacitySystem m_VehicleCapacitySystem;

        private EntityQuery m_CompanyGroup;

        private EntityQuery m_StationGroup;

        private EntityQuery m_OCStationGroup;

        private EndFrameBarrier m_EndFrameBarrier;

        public override int GetUpdateInterval(SystemUpdatePhase phase)
        {
            return 64;
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_VehicleCapacitySystem = World.GetOrCreateSystemManaged<VehicleCapacitySystem>();
            m_EndFrameBarrier = World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_CompanyGroup = SystemAPI.QueryBuilder()
                .WithAll<Game.Companies.StorageCompany, PropertyRenter, PrefabRef, UpdateFrame, CompanyData>()
                .WithAllRW<Resources>()
                .WithNone<StorageTransfer, Deleted>()
                .Build();
            m_StationGroup = SystemAPI.QueryBuilder()
                .WithAll<Game.Companies.StorageCompany, CityServiceUpkeep, PrefabRef>()
                .WithAllRW<Resources>()
                .WithNone<CompanyData, StorageTransfer, Game.Objects.OutsideConnection, Deleted>()
                .Build();
            m_OCStationGroup = SystemAPI.QueryBuilder()
                .WithAll<Game.Companies.StorageCompany, Game.Objects.OutsideConnection, PrefabRef>()
                .WithAllRW<Resources>()
                .WithNone<CompanyData, StorageTransfer, CityServiceUpkeep, Deleted>()
                .Build();
            RequireAnyForUpdate(m_CompanyGroup, m_StationGroup, m_OCStationGroup);
        }

        protected override void OnUpdate()
        {
            uint updateFrameWithInterval = SimulationUtils.GetUpdateFrameWithInterval(m_SimulationSystem.frameIndex, (uint)GetUpdateInterval(SystemUpdatePhase.GameSimulation), 16);
            JobHandle currentHandle = Dependency;

            if (!m_CompanyGroup.IsEmptyIgnoreFilter)
            {
                JobHandle jobHandle = JobChunkExtensions.Schedule(new StorageJob
                {
                    m_EntityType = SystemAPI.GetEntityTypeHandle(),
                    m_CompanyResourceType = SystemAPI.GetBufferTypeHandle<Resources>(true),
                    m_PrefabType = SystemAPI.GetComponentTypeHandle<PrefabRef>(true),
                    m_UpdateFrameType = SystemAPI.GetSharedComponentTypeHandle<UpdateFrame>(),
                    m_TradeCostType = SystemAPI.GetBufferTypeHandle<TradeCost>(),
                    m_PropertyRenterType = SystemAPI.GetComponentTypeHandle<PropertyRenter>(true),
                    m_Limits = SystemAPI.GetComponentLookup<StorageLimitData>(true),
                    m_StorageCompanyDatas = SystemAPI.GetComponentLookup<StorageCompanyData>(true),
                    m_BuildingDatas = SystemAPI.GetComponentLookup<BuildingData>(true),
                    m_Prefabs = SystemAPI.GetComponentLookup<PrefabRef>(true),
                    m_SpawnableBuildingDatas = SystemAPI.GetComponentLookup<SpawnableBuildingData>(true),
                    m_OwnedVehicles = SystemAPI.GetBufferLookup<OwnedVehicle>(true),
                    m_StorageCompanies = SystemAPI.GetComponentLookup<Game.Companies.StorageCompany>(true),
                    m_StorageTransferRequests = SystemAPI.GetBufferLookup<StorageTransferRequest>(),
                    m_Targets = SystemAPI.GetComponentLookup<Target>(true),
                    m_Trucks = SystemAPI.GetComponentLookup<Game.Vehicles.DeliveryTruck>(true),
                    m_LayoutElements = SystemAPI.GetBufferLookup<LayoutElement>(true),
                    m_OutsideConnections = SystemAPI.GetComponentLookup<Game.Objects.OutsideConnection>(true),
                    m_PropertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(true),
                    m_CargoTransportStations = SystemAPI.GetComponentLookup<Game.Buildings.CargoTransportStation>(true),
                    m_GuestVehicles = SystemAPI.GetBufferLookup<GuestVehicle>(true),
                    m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                    m_UpdateFrameIndex = updateFrameWithInterval,
                    m_DeliveryTruckSelectData = m_VehicleCapacitySystem.GetDeliveryTruckSelectData(),
                    m_SimulationFrame = m_SimulationSystem.frameIndex,
                    m_RandomSeed = RandomSeed.Next()
                }, m_CompanyGroup, currentHandle);
                m_EndFrameBarrier.AddJobHandleForProducer(jobHandle);
                currentHandle = jobHandle;
            }

            if (!m_StationGroup.IsEmptyIgnoreFilter)
            {
                JobHandle jobHandle2 = JobChunkExtensions.Schedule(new StationStorageJob
                {
                    m_EntityType = SystemAPI.GetEntityTypeHandle(),
                    m_CompanyResourceType = SystemAPI.GetBufferTypeHandle<Resources>(true),
                    m_PrefabType = SystemAPI.GetComponentTypeHandle<PrefabRef>(true),
                    m_InstalledUpgradeType = SystemAPI.GetBufferTypeHandle<InstalledUpgrade>(true),
                    m_TradeCostType = SystemAPI.GetBufferTypeHandle<TradeCost>(),
                    m_Limits = SystemAPI.GetComponentLookup<StorageLimitData>(true),
                    m_StorageCompanyDatas = SystemAPI.GetComponentLookup<StorageCompanyData>(true),
                    m_PrefabRefData = SystemAPI.GetComponentLookup<PrefabRef>(true),
                    m_OwnedVehicles = SystemAPI.GetBufferLookup<OwnedVehicle>(true),
                    m_StorageCompanies = SystemAPI.GetComponentLookup<Game.Companies.StorageCompany>(true),
                    m_StorageTransferRequests = SystemAPI.GetBufferLookup<StorageTransferRequest>(),
                    m_TripNeededsBuffers = SystemAPI.GetBufferLookup<TripNeeded>(),
                    m_Targets = SystemAPI.GetComponentLookup<Target>(true),
                    m_Trucks = SystemAPI.GetComponentLookup<Game.Vehicles.DeliveryTruck>(true),
                    m_LayoutElements = SystemAPI.GetBufferLookup<LayoutElement>(true),
                    m_ConnectedRouteBuffers = SystemAPI.GetBufferLookup<ConnectedRoute>(true),
                    m_Owners = SystemAPI.GetComponentLookup<Owner>(true),
                    m_ResourceBuffers = SystemAPI.GetBufferLookup<Resources>(true),
                    m_RouteVehicles = SystemAPI.GetBufferLookup<RouteVehicle>(true),
                    m_SubObjectBuffers = SystemAPI.GetBufferLookup<Game.Objects.SubObject>(true),
                    m_TransportLineData = SystemAPI.GetComponentLookup<TransportLineData>(true),
                    m_Connecteds = SystemAPI.GetComponentLookup<Connected>(true),
                    m_OutsideConnections = SystemAPI.GetComponentLookup<Game.Objects.OutsideConnection>(true),
                    m_PropertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(true),
                    m_CargoTransportStations = SystemAPI.GetComponentLookup<Game.Buildings.CargoTransportStation>(true),
                    m_Buildings = SystemAPI.GetComponentLookup<Building>(true),
                    m_CargoTransports = SystemAPI.GetComponentLookup<Game.Vehicles.CargoTransport>(true),
                    m_RouteWaypointBufs = SystemAPI.GetBufferLookup<RouteWaypoint>(true),
                    m_CurrentRoutes = SystemAPI.GetComponentLookup<CurrentRoute>(true),
                    m_Waypoints = SystemAPI.GetComponentLookup<Waypoint>(true),
                    m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                    m_DeliveryTruckSelectData = m_VehicleCapacitySystem.GetDeliveryTruckSelectData(),
                    m_SimulationFrame = m_SimulationSystem.frameIndex,
                    m_RandomSeed = RandomSeed.Next(),
                    m_UpdateInterval = GetUpdateInterval(SystemUpdatePhase.GameSimulation)
                }, m_StationGroup, currentHandle);
                m_EndFrameBarrier.AddJobHandleForProducer(jobHandle2);
                currentHandle = jobHandle2;
            }

            if (!m_OCStationGroup.IsEmptyIgnoreFilter)
            {
                JobHandle jobHandle3 = JobChunkExtensions.Schedule(new OCStationStorageJob
                {
                    m_EntityType = SystemAPI.GetEntityTypeHandle(),
                    m_CompanyResourceType = SystemAPI.GetBufferTypeHandle<Resources>(true),
                    m_PrefabType = SystemAPI.GetComponentTypeHandle<PrefabRef>(true),
                    m_TradeCostType = SystemAPI.GetBufferTypeHandle<TradeCost>(),
                    m_Limits = SystemAPI.GetComponentLookup<StorageLimitData>(true),
                    m_StorageCompanyDatas = SystemAPI.GetComponentLookup<StorageCompanyData>(true),
                    m_PrefabRefData = SystemAPI.GetComponentLookup<PrefabRef>(true),
                    m_StorageCompanies = SystemAPI.GetComponentLookup<Game.Companies.StorageCompany>(true),
                    m_StorageTransferRequests = SystemAPI.GetBufferLookup<StorageTransferRequest>(),
                    m_Targets = SystemAPI.GetComponentLookup<Target>(true),
                    m_LayoutElements = SystemAPI.GetBufferLookup<LayoutElement>(true),
                    m_SubObjectBuffers = SystemAPI.GetBufferLookup<Game.Objects.SubObject>(true),
                    m_TransportLineData = SystemAPI.GetComponentLookup<TransportLineData>(true),
                    m_ConnectedRouteBuffers = SystemAPI.GetBufferLookup<ConnectedRoute>(true),
                    m_Owners = SystemAPI.GetComponentLookup<Owner>(true),
                    m_RouteVehicles = SystemAPI.GetBufferLookup<RouteVehicle>(true),
                    m_ResourceBuffers = SystemAPI.GetBufferLookup<Resources>(true),
                    m_OutsideConnections = SystemAPI.GetComponentLookup<Game.Objects.OutsideConnection>(true),
                    m_Connecteds = SystemAPI.GetComponentLookup<Connected>(true),
                    m_RouteWaypoints = SystemAPI.GetBufferLookup<RouteWaypoint>(true),
                    m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                    m_SimulationFrame = m_SimulationSystem.frameIndex,
                    m_RandomSeed = RandomSeed.Next(),
                    m_UpdateInterval = GetUpdateInterval(SystemUpdatePhase.GameSimulation)
                }, m_OCStationGroup, currentHandle);
                m_EndFrameBarrier.AddJobHandleForProducer(jobHandle3);
                currentHandle = jobHandle3;
            }

            Dependency = currentHandle;
        }

        private static int ReconcileResourceRequests(
            Entity company,
            Entity building,
            Resource resource,
            int currentStock,
            DynamicBuffer<StorageTransferRequest> requests,
            bool station,
            int incomingAmount,
            ref ComponentLookup<Game.Companies.StorageCompany> storageCompanies,
            ref BufferLookup<OwnedVehicle> ownedVehicles,
            ref BufferLookup<StorageTransferRequest> storageTransferRequests,
            ref ComponentLookup<Game.Vehicles.DeliveryTruck> trucks,
            ref ComponentLookup<Target> targets,
            ref BufferLookup<LayoutElement> layoutElements,
            ref ComponentLookup<PropertyRenter> propertyRenters,
            ref ComponentLookup<Game.Objects.OutsideConnection> outsideConnections,
            ref ComponentLookup<Game.Buildings.CargoTransportStation> cargoTransportStations)
        {
            bool isSourceWarehouse = !station && propertyRenters.HasComponent(company) && !cargoTransportStations.HasComponent(company);

            for (int a = 0; a < requests.Length; a++)
            {
                StorageTransferRequest reqA = requests[a];
                if (reqA.m_Resource != resource)
                {
                    continue;
                }
                bool aIncoming = (reqA.m_Flags & StorageTransferFlags.Incoming) != 0;
                for (int b = a + 1; b < requests.Length; b++)
                {
                    StorageTransferRequest reqB = requests[b];
                    if (reqB.m_Resource != resource || reqB.m_Target != reqA.m_Target)
                    {
                        continue;
                    }
                    bool bIncoming = (reqB.m_Flags & StorageTransferFlags.Incoming) != 0;
                    if (aIncoming != bIncoming)
                    {
                        int matched = math.min(reqA.m_Amount, reqB.m_Amount);
                        reqA.m_Amount -= matched;
                        reqB.m_Amount -= matched;
                        requests[a] = reqA;
                        requests[b] = reqB;
                    }
                }
            }

            long projectedStock = currentStock;
            for (int i = 0; i < requests.Length; i++)
            {
                StorageTransferRequest value = requests[i];
                if (value.m_Resource != resource)
                {
                    continue;
                }

                bool isTargetWarehouse = propertyRenters.HasComponent(value.m_Target) && !cargoTransportStations.HasComponent(value.m_Target) && !outsideConnections.HasComponent(value.m_Target);
                if (value.m_Amount <= 0 ||
                    (isSourceWarehouse && isTargetWarehouse) ||
                    !storageCompanies.HasComponent(value.m_Target) ||
                    !storageTransferRequests.HasBuffer(value.m_Target) ||
                    (!propertyRenters.HasComponent(value.m_Target) && !outsideConnections.HasComponent(value.m_Target) && !cargoTransportStations.HasComponent(value.m_Target)))
                {
                    requests.RemoveAtSwapBack(i);
                    i--;
                    continue;
                }
                bool isIncoming = (value.m_Flags & StorageTransferFlags.Incoming) != 0;
                if (isIncoming)
                {
                    int partnerOutgoing = 0;
                    DynamicBuffer<StorageTransferRequest> dynamicBuffer = storageTransferRequests[value.m_Target];
                    for (int j = 0; j < dynamicBuffer.Length; j++)
                    {
                        StorageTransferRequest storageTransferRequest = dynamicBuffer[j];
                        if ((storageTransferRequest.m_Target == company || storageTransferRequest.m_Target == building) && storageTransferRequest.m_Resource == resource && (storageTransferRequest.m_Flags & StorageTransferFlags.Incoming) == 0)
                        {
                            partnerOutgoing += storageTransferRequest.m_Amount;
                        }
                    }
                    int inTransitTrucks = 0;
                    if (ownedVehicles.HasBuffer(value.m_Target))
                    {
                        DynamicBuffer<OwnedVehicle> dynamicBuffer2 = ownedVehicles[value.m_Target];
                        for (int k = 0; k < dynamicBuffer2.Length; k++)
                        {
                            Entity vehicle = dynamicBuffer2[k].m_Vehicle;
                            if (!trucks.HasComponent(vehicle) || !targets.HasComponent(vehicle))
                            {
                                continue;
                            }
                            Game.Vehicles.DeliveryTruck deliveryTruck = trucks[vehicle];
                            if ((deliveryTruck.m_State & (DeliveryTruckFlags.Buying | DeliveryTruckFlags.Returning)) != 0)
                            {
                                continue;
                            }
                            Entity target = targets[vehicle].m_Target;
                            if (!(target == company) && !(target == building))
                            {
                                continue;
                            }
                            int truckAmount = 0;
                            if (deliveryTruck.m_Resource == resource)
                            {
                                truckAmount += deliveryTruck.m_Amount;
                            }
                            if (layoutElements.HasBuffer(vehicle))
                            {
                                DynamicBuffer<LayoutElement> dynamicBuffer3 = layoutElements[vehicle];
                                for (int l = 0; l < dynamicBuffer3.Length; l++)
                                {
                                    Entity vehicle2 = dynamicBuffer3[l].m_Vehicle;
                                    if (vehicle2 != vehicle && trucks.HasComponent(vehicle2))
                                    {
                                        deliveryTruck = trucks[vehicle2];
                                        if (deliveryTruck.m_Resource == resource &&
                                            (deliveryTruck.m_State & (DeliveryTruckFlags.Buying | DeliveryTruckFlags.Returning)) == 0
                                        )
                                        {
                                            truckAmount += deliveryTruck.m_Amount;
                                        }
                                    }
                                }
                            }
                            inTransitTrucks += truckAmount;
                        }
                    }
                    if (station && partnerOutgoing + inTransitTrucks < value.m_Amount && incomingAmount > 0)
                    {
                        int matchedCargo = math.min(value.m_Amount - inTransitTrucks - partnerOutgoing, incomingAmount);
                        inTransitTrucks += matchedCargo;
                        incomingAmount -= matchedCargo;
                    }
                    if (inTransitTrucks + partnerOutgoing == 0)
                    {
                        requests.RemoveAtSwapBack(i);
                        i--;
                        continue;
                    }
                    if (inTransitTrucks + partnerOutgoing < value.m_Amount)
                    {
                        value.m_Amount = inTransitTrucks + partnerOutgoing;
                        requests[i] = value;
                    }
                }
                else
                {
                    int partnerIncoming = 0;
                    DynamicBuffer<StorageTransferRequest> dynamicBuffer4 = storageTransferRequests[value.m_Target];
                    for (int m = 0; m < dynamicBuffer4.Length; m++)
                    {
                        StorageTransferRequest storageTransferRequest2 = dynamicBuffer4[m];
                        if ((storageTransferRequest2.m_Target == company || storageTransferRequest2.m_Target == building) && storageTransferRequest2.m_Resource == resource && (storageTransferRequest2.m_Flags & StorageTransferFlags.Incoming) != 0)
                        {
                            partnerIncoming += storageTransferRequest2.m_Amount;
                        }
                    }
                    if (partnerIncoming == 0)
                    {
                        requests.RemoveAtSwapBack(i);
                        i--;
                        continue;
                    }
                    if (partnerIncoming < value.m_Amount)
                    {
                        value.m_Amount = partnerIncoming;
                        requests[i] = value;
                    }
                }
                projectedStock += (isIncoming ? value.m_Amount : (-value.m_Amount));
            }
            if (station)
            {
                long totalIncoming = 0L;
                for (int i = 0; i < requests.Length; i++)
                {
                    StorageTransferRequest req = requests[i];
                    if (req.m_Resource == resource && (req.m_Flags & StorageTransferFlags.Incoming) != 0)
                    {
                        totalIncoming += req.m_Amount;
                    }
                }

                long remainingSupply = (long)math.max(0, currentStock) + totalIncoming;
                for (int i = 0; i < requests.Length; i++)
                {
                    StorageTransferRequest req = requests[i];
                    if (req.m_Resource != resource || (req.m_Flags & StorageTransferFlags.Incoming) != 0)
                    {
                        continue;
                    }

                    if (remainingSupply <= 0L)
                    {
                        projectedStock += req.m_Amount;
                        requests.RemoveAtSwapBack(i);
                        i--;
                        continue;
                    }

                    if (req.m_Amount > remainingSupply)
                    {
                        int clamped = (int)math.min(remainingSupply, (long)int.MaxValue);
                        projectedStock += req.m_Amount - clamped;
                        req.m_Amount = clamped;
                        requests[i] = req;
                    }
                    remainingSupply -= req.m_Amount;
                }
            }
            return (int)math.clamp(projectedStock, (long)int.MinValue, (long)int.MaxValue);
        }

        private static bool ProcessStorage(int chunkIndex, Entity company, Entity building, Resource resource, StorageCompanyData storageCompanyData, DynamicBuffer<Resources> resourceBuffer, DynamicBuffer<StorageTransferRequest> requests, StorageLimitData limitData, SpawnableBuildingData spawnableData, BuildingData buildingData, DeliveryTruckSelectData truckSelectData, uint simulationFrame, DynamicBuffer<TradeCost> tradeCosts, EntityCommandBuffer.ParallelWriter commandBuffer, bool station, bool hasConnectedRoute, bool allowImport, int incomingAmount, ref Random random, ref ComponentLookup<Game.Companies.StorageCompany> storageCompanies, ref BufferLookup<OwnedVehicle> ownedVehicles, ref BufferLookup<StorageTransferRequest> storageTransferRequests, ref ComponentLookup<Game.Vehicles.DeliveryTruck> trucks, ref ComponentLookup<Target> targets, ref BufferLookup<LayoutElement> layoutElements, ref ComponentLookup<PropertyRenter> propertyRenters, ref ComponentLookup<Game.Objects.OutsideConnection> outsideConnections, ref ComponentLookup<Game.Buildings.CargoTransportStation> cargoTransportStations)
        {
            bool flag = false;
            int num = EconomyUtils.CountResources(storageCompanyData.m_StoredResources);
            if (num == 0)
            {
                return false;
            }
            int num2 = limitData.GetAdjustedLimitForWarehouse(spawnableData, buildingData) / num;
            if ((storageCompanyData.m_StoredResources & resource) != Resource.NoResource)
            {
                int resources = EconomyUtils.GetResources(resource, resourceBuffer);
                int num3 = ReconcileResourceRequests(company, building, resource, resources, requests, station, incomingAmount, ref storageCompanies, ref ownedVehicles, ref storageTransferRequests, ref trucks, ref targets, ref layoutElements, ref propertyRenters, ref outsideConnections, ref cargoTransportStations);
                int num9 = num2 - resources;
                TradeCost tradeCost = EconomyUtils.GetTradeCost(resource, tradeCosts);
                if (station && tradeCost.m_LastTransferRequestTime == 0L)
                {
                    tradeCost.m_LastTransferRequestTime = simulationFrame - kTransferCooldown / 2;
                    EconomyUtils.SetTradeCost(resource, tradeCost, tradeCosts, keepLastTime: false);
                }
                if (simulationFrame - tradeCost.m_LastTransferRequestTime >= kTransferCooldown + random.NextInt(storageCompanyData.m_TransportInterval.x, storageCompanyData.m_TransportInterval.y) || tradeCost.m_LastTransferRequestTime == 0L)
                {
                    int num10 = (station ? kStationExportStartAmount : kStorageExportStartAmount);
                    num10 = (int)math.min(math.ceil((float)num2 * 0.8f / 10000f) * 10000f, num10);
                    int num11 = (station ? kStationLowStockAmount : kStorageLowStockAmount);
                    num11 = (int)math.min(math.ceil((float)num2 * 0.5f / 10000f) * 10000f, num11);
                    int num12 = (station ? kStationMinimalTransferAmount : kStorageMinimalTransferAmount);
                    num12 = (int)math.min(math.ceil((float)num2 * 0.5f / 10000f) * 10000f, num12);
                    int num13 = (num10 - num11) / 2 + num11;
                    if (resources > num10 && num3 > num10)
                    {
                        int num14 = 0;
                        int max = 0;
                        if (!station)
                        {
                            truckSelectData.GetCapacityRange(resource, out var _, out max);
                            truckSelectData.TrySelectItem(ref random, resource, math.min(resources - num13, max), out var item);
                            if (item.m_Capacity > 0)
                            {
                                max = item.m_Capacity * math.max(max / item.m_Capacity, 1);
                            }
                            num14 = item.m_Cost;
                        }
                        else
                        {
                            max = kStationMinimalTransferAmount;
                        }
                        if (station || (float)num14 / (float)math.min(resources, max) < kMaxTransportUnitCost)
                        {
                            commandBuffer.AddComponent(chunkIndex, company, new StorageTransfer
                            {
                                m_Resource = resource,
                                m_Amount = max
                            });
                            tradeCost.m_LastTransferRequestTime = simulationFrame;
                            EconomyUtils.SetTradeCost(resource, tradeCost, tradeCosts, keepLastTime: false);
                            flag = true;
                        }
                    }
                    else if (allowImport && resources < num11 && num3 < num11)
                    {
                        if (station && !hasConnectedRoute)
                        {
                            return false;
                        }
                        StorageTransfer component = new StorageTransfer
                        {
                            m_Resource = resource
                        };
                        int num15 = math.min((int)((float)num9 * 0.9f), math.max(num13 - resources, num12));
                        component.m_Amount = -num15;
                        if (!station)
                        {
                            truckSelectData.TrySelectItem(ref random, resource, num15, out var item2);
                            if (item2.m_Capacity > 0)
                            {
                                component.m_Amount = -math.max(num15 / item2.m_Capacity, 1) * item2.m_Capacity;
                            }
                        }
                        commandBuffer.AddComponent(chunkIndex, company, component);
                        tradeCost.m_LastTransferRequestTime = simulationFrame;
                        flag = true;
                    }
                    if (random.NextInt(kCostFadeProbability) == 0)
                    {
                        tradeCost.m_BuyCost *= 0.99f;
                        tradeCost.m_SellCost *= 0.99f;
                        if (!flag)
                        {
                            EconomyUtils.SetTradeCost(resource, tradeCost, tradeCosts, keepLastTime: false);
                        }
                    }
                    if (flag)
                    {
                        EconomyUtils.SetTradeCost(resource, tradeCost, tradeCosts, keepLastTime: false);
                    }
                }
            }
            return flag;
        }

        public void PostDeserialize(Context context)
        {
            if (!(context.version < Version.storageConditionReset))
            {
                return;
            }
            NativeArray<Entity> nativeArray = m_CompanyGroup.ToEntityArray(Allocator.Temp);
            foreach (Entity item in nativeArray)
            {
                EntityManager.GetBuffer<TradeCost>(item).Clear();
            }
            nativeArray.Dispose();
            nativeArray = m_StationGroup.ToEntityArray(Allocator.Temp);
            foreach (Entity item2 in nativeArray)
            {
                EntityManager.GetBuffer<TradeCost>(item2).Clear();
            }
            nativeArray.Dispose();
        }

        public VGFStorageCompanySystem()
        {
        }
    }
}