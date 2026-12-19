using Game;
using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using Unity.Assertions;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace VirtualGoodsFix.Systems
{
    public partial class VGFResourceExporterSystem : GameSystemBase
    {
        private struct ExportEvent
        {
            public Resource m_Resource;

            public Entity m_Seller;

            public int m_Amount;

            public int m_RequestedAmount;

            public Entity m_Buyer;

            public float m_Distance;

            public bool m_IsPhysical;
        }

        private struct PartnerIncoming
        {
            public long m_Request;

            public long m_Truck;
        }

        private static long GetCommittedStock(
            Entity destination,
            Resource resource,
            ref BufferLookup<Game.Economy.Resources> resources,
            ref BufferLookup<StorageTransferRequest> storageTransferRequests,
            ref BufferLookup<GuestVehicle> guestVehicles,
            ref BufferLookup<LayoutElement> layoutElements,
            ref ComponentLookup<Game.Vehicles.DeliveryTruck> deliveryTrucks,
            ref ComponentLookup<Owner> owners,
            ref ComponentLookup<Game.Companies.StorageCompany> storageCompanies)
        {
            long committed = 0L;

            if (resources.TryGetBuffer(destination, out DynamicBuffer<Game.Economy.Resources> destResources))
            {
                committed += math.max(0, EconomyUtils.GetResources(resource, destResources));
            }

            NativeHashMap<Entity, PartnerIncoming> partnerTotals = default;

            if (storageTransferRequests.TryGetBuffer(destination, out DynamicBuffer<StorageTransferRequest> transferRequests))
            {
                for (int i = 0; i < transferRequests.Length; i++)
                {
                    StorageTransferRequest req = transferRequests[i];
                    if (req.m_Resource == resource && (req.m_Flags & StorageTransferFlags.Incoming) != 0)
                    {
                        long amount = math.max(0, req.m_Amount);
                        if (amount <= 0L)
                        {
                            continue;
                        }

                        if (!partnerTotals.IsCreated)
                        {
                            partnerTotals = new NativeHashMap<Entity, PartnerIncoming>(8, Allocator.Temp);
                        }

                        if (partnerTotals.TryGetValue(req.m_Target, out PartnerIncoming totals))
                        {
                            totals.m_Request += amount;
                            partnerTotals[req.m_Target] = totals;
                        }
                        else
                        {
                            partnerTotals.Add(req.m_Target, new PartnerIncoming { m_Request = amount });
                        }
                    }
                }
            }

            long nonStorageTrucks = 0L;
            if (guestVehicles.TryGetBuffer(destination, out DynamicBuffer<GuestVehicle> destGuestVehicles))
            {
                for (int i = 0; i < destGuestVehicles.Length; i++)
                {
                    Entity vehicle = destGuestVehicles[i].m_Vehicle;
                    long truckAmount = 0L;

                    if (layoutElements.TryGetBuffer(vehicle, out DynamicBuffer<LayoutElement> layout) && layout.Length > 0)
                    {
                        for (int j = 0; j < layout.Length; j++)
                        {
                            if (deliveryTrucks.TryGetComponent(layout[j].m_Vehicle, out Game.Vehicles.DeliveryTruck trailerTruck) &&
                                trailerTruck.m_Resource == resource &&
                                (trailerTruck.m_State & DeliveryTruckFlags.Buying) == 0)
                            {
                                truckAmount += math.max(0, trailerTruck.m_Amount);
                            }
                        }
                    }
                    else if (deliveryTrucks.TryGetComponent(vehicle, out Game.Vehicles.DeliveryTruck truck) &&
                             truck.m_Resource == resource &&
                             (truck.m_State & DeliveryTruckFlags.Buying) == 0)
                    {
                        truckAmount += math.max(0, truck.m_Amount);
                    }

                    if (truckAmount > 0L)
                    {
                        if (owners.TryGetComponent(vehicle, out Owner owner) &&
                            storageCompanies.HasComponent(owner.m_Owner))
                        {
                            if (!partnerTotals.IsCreated)
                            {
                                partnerTotals = new NativeHashMap<Entity, PartnerIncoming>(8, Allocator.Temp);
                            }

                            if (partnerTotals.TryGetValue(owner.m_Owner, out PartnerIncoming totals))
                            {
                                totals.m_Truck += truckAmount;
                                partnerTotals[owner.m_Owner] = totals;
                            }
                            else
                            {
                                partnerTotals.Add(owner.m_Owner, new PartnerIncoming { m_Truck = truckAmount });
                            }
                        }
                        else
                        {
                            nonStorageTrucks += truckAmount;
                        }
                    }
                }
            }

            long storageIncoming = 0L;
            if (partnerTotals.IsCreated)
            {
                foreach (var entry in partnerTotals)
                {
                    storageIncoming += math.max(entry.Value.m_Request, entry.Value.m_Truck);
                }
                partnerTotals.Dispose();
            }

            return committed + storageIncoming + nonStorageTrucks;
        }

        [BurstCompile]
        private struct ExportJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;

            [ReadOnly]
            public ComponentTypeHandle<ResourceExporter> m_ResourceExporterType;

            [ReadOnly]
            public BufferTypeHandle<TripNeeded> m_TripType;

            [ReadOnly]
            public ComponentLookup<PathInformation> m_PathInformation;

            [ReadOnly]
            public ComponentLookup<Game.Companies.StorageCompany> m_StorageCompanies;

            [ReadOnly]
            public ComponentLookup<StorageCompanyData> m_StorageCompanyDatas;

            [ReadOnly]
            public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            [ReadOnly]
            public ComponentLookup<Game.Buildings.CargoTransportStation> m_CargoTransportStations;

            [ReadOnly]
            public ResourcePrefabs m_ResourcePrefabs;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_PrefabRefs;

            [ReadOnly]
            public ComponentLookup<ResourceData> m_ResourceDatas;

            [ReadOnly]
            public ComponentLookup<StorageLimitData> m_StorageLimitDatas;

            [ReadOnly]
            public ComponentLookup<SpawnableBuildingData> m_SpawnableBuildingDatas;

            [ReadOnly]
            public ComponentLookup<BuildingData> m_BuildingDatas;

            [ReadOnly]
            public DeliveryTruckSelectData m_DeliveryTruckSelectData;

            [ReadOnly]
            public ComponentLookup<Game.Vehicles.DeliveryTruck> m_DeliveryTrucks;

            [ReadOnly]
            public BufferLookup<Game.Economy.Resources> m_Resources;

            [ReadOnly]
            public BufferLookup<StorageTransferRequest> m_StorageTransferRequests;

            [ReadOnly]
            public BufferLookup<GuestVehicle> m_GuestVehicles;

            [ReadOnly]
            public BufferLookup<LayoutElement> m_LayoutElements;

            [ReadOnly]
            public ComponentTypeSet m_PathfindTypes;

            public NativeQueue<ExportEvent>.ParallelWriter m_ExportQueue;

            public NativeQueue<SetupQueueItem>.ParallelWriter m_PathfindQueue;

            public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

            [ReadOnly]
            public RandomSeed m_RandomSeed;

            [ReadOnly]
            public ComponentLookup<Owner> m_Owners;

            [ReadOnly]
            public BufferLookup<InstalledUpgrade> m_InstalledUpgrades;

            private int GetPerResourceLimit(Entity destination, Resource resource)
            {
                if (!m_PrefabRefs.TryGetComponent(destination, out PrefabRef companyPrefab) ||
                    !m_StorageCompanyDatas.TryGetComponent(companyPrefab.m_Prefab, out StorageCompanyData storageCompanyData))
                {
                    return 0;
                }

                if ((storageCompanyData.m_StoredResources & resource) == Resource.NoResource)
                {
                    return 0;
                }

                int resourceCount = math.max(1, EconomyUtils.CountResources(storageCompanyData.m_StoredResources));
                int totalLimit = 0;

                if (m_PropertyRenters.TryGetComponent(destination, out PropertyRenter propertyRenter))
                {
                    Entity property = propertyRenter.m_Property;
                    if (m_PrefabRefs.TryGetComponent(property, out PrefabRef buildingPrefab) &&
                        m_StorageLimitDatas.TryGetComponent(buildingPrefab.m_Prefab, out StorageLimitData warehouseLimit))
                    {
                        if (m_SpawnableBuildingDatas.TryGetComponent(buildingPrefab.m_Prefab, out SpawnableBuildingData spawnableData) &&
                            m_BuildingDatas.TryGetComponent(buildingPrefab.m_Prefab, out BuildingData buildingData))
                        {
                            totalLimit = warehouseLimit.GetAdjustedLimitForWarehouse(spawnableData, buildingData);
                        }
                        else
                        {
                            totalLimit = warehouseLimit.m_Limit;
                        }
                    }
                }
                else if (m_CargoTransportStations.HasComponent(destination) &&
                         m_StorageLimitDatas.TryGetComponent(companyPrefab.m_Prefab, out StorageLimitData stationLimit))
                {
                    if (m_InstalledUpgrades.TryGetBuffer(destination, out DynamicBuffer<InstalledUpgrade> upgrades))
                    {
                        UpgradeUtils.CombineStats(ref stationLimit, upgrades, ref m_PrefabRefs, ref m_StorageLimitDatas);
                    }
                    totalLimit = stationLimit.m_Limit;
                }

                return totalLimit / resourceCount;
            }

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Unity.Mathematics.Random random = m_RandomSeed.GetRandom(unfilteredChunkIndex);
                NativeArray<ResourceExporter> exporters = chunk.GetNativeArray(ref m_ResourceExporterType);
                NativeArray<Entity> entities = chunk.GetNativeArray(m_EntityType);
                BufferAccessor<TripNeeded> tripBuffers = chunk.GetBufferAccessor(ref m_TripType);

                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity entity = entities[i];
                    ResourceExporter resourceExporter = exporters[i];
                    DynamicBuffer<TripNeeded> trips = tripBuffers[i];

                    bool alreadyExporting = false;
                    for (int j = 0; j < trips.Length; j++)
                    {
                        if (trips[j].m_Purpose == Purpose.Exporting)
                        {
                            alreadyExporting = true;
                            break;
                        }
                    }
                    if (alreadyExporting)
                    {
                        m_CommandBuffer.RemoveComponent<ResourceExporter>(unfilteredChunkIndex, entity);
                        if (m_PathInformation.HasComponent(entity))
                        {
                            m_CommandBuffer.RemoveComponent(unfilteredChunkIndex, entity, in m_PathfindTypes);
                        }
                        continue;
                    }

                    Entity resourcePrefab = m_ResourcePrefabs[resourceExporter.m_Resource];
                    if (m_ResourceDatas.HasComponent(resourcePrefab) && EconomyUtils.GetWeight(resourceExporter.m_Resource, m_ResourcePrefabs, ref m_ResourceDatas) == 0f)
                    {
                        m_CommandBuffer.RemoveComponent<ResourceExporter>(unfilteredChunkIndex, entity);
                        m_ExportQueue.Enqueue(new ExportEvent
                        {
                            m_Seller = entity,
                            m_Buyer = Entity.Null,
                            m_Distance = 0f,
                            m_Amount = resourceExporter.m_Amount,
                            m_RequestedAmount = resourceExporter.m_Amount,
                            m_Resource = resourceExporter.m_Resource,
                            m_IsPhysical = false
                        });
                    }
                    else if (m_PathInformation.TryGetComponent(entity, out PathInformation pathInformation))
                    {
                        if ((pathInformation.m_State & PathFlags.Pending) != 0)
                        {
                            continue;
                        }

                        Entity destination = pathInformation.m_Destination;
                        if (m_StorageCompanies.HasComponent(destination))
                        {
                            int truckAmount = resourceExporter.m_Amount;
                            if (m_DeliveryTruckSelectData.TrySelectItem(ref random, resourceExporter.m_Resource, resourceExporter.m_Amount, out var item))
                            {
                                truckAmount = math.min(resourceExporter.m_Amount, item.m_Capacity);
                            }

                            bool isOutsideConnection = m_OutsideConnections.HasComponent(destination);
                            if (!isOutsideConnection)
                            {
                                int perResourceLimit = GetPerResourceLimit(destination, resourceExporter.m_Resource);
                                long committedStock = GetCommittedStock(
                                    destination,
                                    resourceExporter.m_Resource,
                                    ref m_Resources,
                                    ref m_StorageTransferRequests,
                                    ref m_GuestVehicles,
                                    ref m_LayoutElements,
                                    ref m_DeliveryTrucks,
                                    ref m_Owners,
                                    ref m_StorageCompanies
                                );
                                long remainingSpace = (long)perResourceLimit - committedStock;
                                if (remainingSpace <= 0L)
                                {
                                    // Local warehouse/station is full: fall back directly to an Outside Connection
                                    FindTarget(unfilteredChunkIndex, entity, resourceExporter.m_Resource, resourceExporter.m_Amount, forceOutsideConnection: true, alreadyHasPathfindComponents: true);
                                    continue;
                                }
                                truckAmount = (int)math.min((long)truckAmount, remainingSpace);
                            }

                            if (truckAmount <= 0)
                            {
                                m_CommandBuffer.RemoveComponent<ResourceExporter>(unfilteredChunkIndex, entity);
                                m_CommandBuffer.RemoveComponent(unfilteredChunkIndex, entity, in m_PathfindTypes);
                                continue;
                            }

                            m_ExportQueue.Enqueue(new ExportEvent
                            {
                                m_Seller = entity,
                                m_Buyer = destination,
                                m_Distance = pathInformation.m_Distance,
                                m_Amount = truckAmount,
                                m_RequestedAmount = resourceExporter.m_Amount,
                                m_Resource = resourceExporter.m_Resource,
                                m_IsPhysical = true
                            });

                            m_CommandBuffer.RemoveComponent<ResourceExporter>(unfilteredChunkIndex, entity);
                            m_CommandBuffer.RemoveComponent(unfilteredChunkIndex, entity, in m_PathfindTypes);
                        }
                        else
                        {
                            m_CommandBuffer.RemoveComponent<ResourceExporter>(unfilteredChunkIndex, entity);
                            m_CommandBuffer.RemoveComponent(unfilteredChunkIndex, entity, in m_PathfindTypes);
                        }
                    }
                    else
                    {
                        FindTarget(unfilteredChunkIndex, entity, resourceExporter.m_Resource, resourceExporter.m_Amount, forceOutsideConnection: false, alreadyHasPathfindComponents: false);
                    }
                }
            }

            private void FindTarget(int chunkIndex, Entity exporter, Resource resource, int amount, bool forceOutsideConnection, bool alreadyHasPathfindComponents)
            {
                if (!alreadyHasPathfindComponents)
                {
                    m_CommandBuffer.AddComponent(chunkIndex, exporter, in m_PathfindTypes);
                }
                else
                {
                    m_CommandBuffer.SetBuffer<PathElement>(chunkIndex, exporter).Clear();
                }

                m_CommandBuffer.SetComponent(chunkIndex, exporter, new PathInformation
                {
                    m_State = PathFlags.Pending
                });

                float transportCost = EconomyUtils.GetTransportCost(1f, amount, m_ResourceDatas[m_ResourcePrefabs[resource]].m_Weight, StorageTransferFlags.Car);
                PathfindParameters parameters = new PathfindParameters
                {
                    m_MaxSpeed = 111.111115f,
                    m_WalkSpeed = 5.555556f,
                    m_Weights = new PathfindWeights(0.01f, 0.01f, transportCost, 0.01f),
                    m_Methods = (PathMethod.Road | PathMethod.CargoLoading),
                    m_IgnoredRules = (RuleFlags.ForbidSlowTraffic | RuleFlags.AvoidBicycles)
                };
                SetupQueueTarget origin = new SetupQueueTarget
                {
                    m_Type = SetupTargetType.CurrentLocation,
                    m_Methods = (PathMethod.Road | PathMethod.CargoLoading),
                    m_RoadTypes = RoadTypes.Car
                };
                SetupQueueTarget destination = new SetupQueueTarget
                {
                    m_Type = forceOutsideConnection ? SetupTargetType.OutsideConnection : SetupTargetType.ResourceExport,
                    m_Methods = (PathMethod.Road | PathMethod.CargoLoading),
                    m_RoadTypes = RoadTypes.Car,
                    m_Resource = resource,
                    m_Value = amount
                };
                m_PathfindQueue.Enqueue(new SetupQueueItem(exporter, parameters, origin, destination));
            }

            void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
            }
        }

        [BurstCompile]
        private struct HandleExportsJob : IJob
        {
            [DeallocateOnJobCompletion]
            [ReadOnly]
            public NativeArray<Entity> m_OutsideConnectionEntities;

            public BufferLookup<Game.Economy.Resources> m_Resources;

            public BufferLookup<TripNeeded> m_Trips;

            [ReadOnly]
            public ComponentLookup<ResourceData> m_ResourceDatas;

            [ReadOnly]
            public ComponentLookup<Game.Companies.StorageCompany> m_Storages;

            [ReadOnly]
            public ComponentLookup<StorageCompanyData> m_StorageCompanyDatas;

            [ReadOnly]
            public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            [ReadOnly]
            public ComponentLookup<Game.Buildings.CargoTransportStation> m_CargoTransportStations;

            [ReadOnly]
            public ComponentLookup<PrefabRef> m_PrefabRefs;

            [ReadOnly]
            public ComponentLookup<StorageLimitData> m_StorageLimitDatas;

            [ReadOnly]
            public ComponentLookup<SpawnableBuildingData> m_SpawnableBuildingDatas;

            [ReadOnly]
            public ComponentLookup<BuildingData> m_BuildingDatas;

            [ReadOnly]
            public ComponentLookup<OutsideConnectionData> m_OutsideConnectionDatas;

            [ReadOnly]
            public ComponentLookup<Game.Vehicles.DeliveryTruck> m_DeliveryTrucks;

            [ReadOnly]
            public BufferLookup<StorageTransferRequest> m_StorageTransferRequests;

            [ReadOnly]
            public BufferLookup<GuestVehicle> m_GuestVehicles;

            [ReadOnly]
            public BufferLookup<LayoutElement> m_LayoutElements;

            public BufferLookup<TradeCost> m_TradeCosts;

            [ReadOnly]
            public ResourcePrefabs m_ResourcePrefabs;

            public NativeQueue<ExportEvent> m_ExportQueue;

            public EntityCommandBuffer m_CommandBuffer;

            [ReadOnly]
            public ComponentLookup<Owner> m_Owners;

            [ReadOnly]
            public BufferLookup<InstalledUpgrade> m_InstalledUpgrades;

            [ReadOnly]
            public uint m_FrameIndex;

            public Unity.Mathematics.Random m_Random;

            private static long MakeClaimKey(Entity destination, Resource resource)
            {
                int resourceIndex = EconomyUtils.GetResourceIndex(resource);
                return ((long)destination.Index << 16) | (uint)(resourceIndex & 0xFFFF);
            }

            private long GetInitialRemainingSpace(Entity destination, Resource resource)
            {
                if (!m_PrefabRefs.TryGetComponent(destination, out PrefabRef companyPrefab) ||
                    !m_StorageCompanyDatas.TryGetComponent(companyPrefab.m_Prefab, out StorageCompanyData storageCompanyData))
                {
                    return 0L;
                }

                if ((storageCompanyData.m_StoredResources & resource) == Resource.NoResource)
                {
                    return 0L;
                }

                int resourceCount = math.max(1, EconomyUtils.CountResources(storageCompanyData.m_StoredResources));
                int totalLimit = 0;

                if (m_PropertyRenters.TryGetComponent(destination, out PropertyRenter propertyRenter))
                {
                    Entity property = propertyRenter.m_Property;
                    if (m_PrefabRefs.TryGetComponent(property, out PrefabRef buildingPrefab) &&
                        m_StorageLimitDatas.TryGetComponent(buildingPrefab.m_Prefab, out StorageLimitData warehouseLimit))
                    {
                        if (m_SpawnableBuildingDatas.TryGetComponent(buildingPrefab.m_Prefab, out SpawnableBuildingData spawnableData) &&
                            m_BuildingDatas.TryGetComponent(buildingPrefab.m_Prefab, out BuildingData buildingData))
                        {
                            totalLimit = warehouseLimit.GetAdjustedLimitForWarehouse(spawnableData, buildingData);
                        }
                        else
                        {
                            totalLimit = warehouseLimit.m_Limit;
                        }
                    }
                }
                else if (m_CargoTransportStations.HasComponent(destination) &&
                         m_StorageLimitDatas.TryGetComponent(companyPrefab.m_Prefab, out StorageLimitData stationLimit))
                {
                    if (m_InstalledUpgrades.TryGetBuffer(destination, out DynamicBuffer<InstalledUpgrade> upgrades))
                    {
                        UpgradeUtils.CombineStats(ref stationLimit, upgrades, ref m_PrefabRefs, ref m_StorageLimitDatas);
                    }
                    totalLimit = stationLimit.m_Limit;
                }

                long perResourceLimit = totalLimit / resourceCount;
                long committed = GetCommittedStock(
                    destination,
                    resource,
                    ref m_Resources,
                    ref m_StorageTransferRequests,
                    ref m_GuestVehicles,
                    ref m_LayoutElements,
                    ref m_DeliveryTrucks,
                    ref m_Owners,
                    ref m_Storages);

                return math.max(0L, perResourceLimit - committed);
            }

            public void Execute()
            {
                NativeHashMap<long, long> remainingSpaceByTarget = new NativeHashMap<long, long>(64, Allocator.Temp);

                ExportEvent item;
                while (m_ExportQueue.TryDequeue(out item))
                {
                    if (!m_Resources.TryGetBuffer(item.m_Seller, out DynamicBuffer<Game.Economy.Resources> sellerResources))
                    {
                        continue;
                    }

                    int availableStock = EconomyUtils.GetResources(item.m_Resource, sellerResources);
                    if (item.m_Amount <= 0 || availableStock <= 0)
                    {
                        continue;
                    }

                    float industrialPrice = EconomyUtils.GetIndustrialPrice(item.m_Resource, m_ResourcePrefabs, ref m_ResourceDatas);
                    int maxSafeAmount = (industrialPrice > 0f) ? ((int)(2.1474836E+09f / industrialPrice) - 1000) : item.m_Amount;
                    item.m_Amount = math.min(math.min(item.m_Amount, availableStock), maxSafeAmount);
                    if (item.m_Amount <= 0)
                    {
                        continue;
                    }

                    float weight = EconomyUtils.GetWeight(item.m_Resource, m_ResourcePrefabs, ref m_ResourceDatas);
                    bool isVirtual = weight == 0f || !item.m_IsPhysical;

                    if (!isVirtual && m_Storages.HasComponent(item.m_Buyer))
                    {
                        if (!m_Trips.TryGetBuffer(item.m_Seller, out DynamicBuffer<TripNeeded> trips))
                        {
                            continue;
                        }

                        bool isOutsideConnection = m_OutsideConnections.HasComponent(item.m_Buyer);
                        if (!isOutsideConnection)
                        {
                            long key = MakeClaimKey(item.m_Buyer, item.m_Resource);
                            if (!remainingSpaceByTarget.TryGetValue(key, out long remainingSpace))
                            {
                                remainingSpace = GetInitialRemainingSpace(item.m_Buyer, item.m_Resource);
                            }

                            if (remainingSpace <= 0L)
                            {
                                // Another factory claimed the last space this frame: re-add ResourceExporter so it routes to an OC next tick
                                m_CommandBuffer.AddComponent(item.m_Seller, new ResourceExporter
                                {
                                    m_Resource = item.m_Resource,
                                    m_Amount = item.m_RequestedAmount
                                });
                                continue;
                            }

                            item.m_Amount = (int)math.min((long)item.m_Amount, remainingSpace);
                            remainingSpaceByTarget[key] = remainingSpace - item.m_Amount;
                        }

                        if (m_TradeCosts.TryGetBuffer(item.m_Buyer, out DynamicBuffer<TradeCost> buyerCosts) &&
                            m_TradeCosts.TryGetBuffer(item.m_Seller, out DynamicBuffer<TradeCost> sellerCosts))
                        {
                            float unitTransportCost = (float)EconomyUtils.GetTransportCost(item.m_Distance, item.m_Resource, item.m_Amount, weight) / (float)item.m_Amount;

                            TradeCost buyerTradeCost = EconomyUtils.GetTradeCost(item.m_Resource, buyerCosts);
                            Assert.IsTrue(!float.IsNaN(buyerTradeCost.m_BuyCost), $"NaN error of Entity:{item.m_Buyer.Index}");
                            buyerTradeCost.m_BuyCost = math.lerp(buyerTradeCost.m_BuyCost, unitTransportCost, 0.5f);
                            Assert.IsTrue(!float.IsNaN(buyerTradeCost.m_BuyCost), $"NaN error of Entity:{item.m_Buyer.Index}");
                            EconomyUtils.SetTradeCost(item.m_Resource, buyerTradeCost, buyerCosts, keepLastTime: true);

                            TradeCost sellerTradeCost = EconomyUtils.GetTradeCost(item.m_Resource, sellerCosts);
                            sellerTradeCost.m_SellCost = math.lerp(sellerTradeCost.m_SellCost, unitTransportCost, 0.5f);
                            EconomyUtils.SetTradeCost(item.m_Resource, sellerTradeCost, sellerCosts, keepLastTime: true);
                        }

                        m_CommandBuffer.AddBuffer<CurrentTrading>(item.m_Seller).Add(new CurrentTrading
                        {
                            m_TradingResource = item.m_Resource,
                            m_TradingResourceAmount = -item.m_Amount,
                            m_OutsideConnectionType = (isOutsideConnection ? BuildingUtils.GetOutsideConnectionType(item.m_Buyer, ref m_PrefabRefs, ref m_OutsideConnectionDatas) : OutsideConnectionTransferType.None),
                            m_TradingStartFrameIndex = m_FrameIndex
                        });

                        trips.Add(new TripNeeded
                        {
                            m_TargetAgent = item.m_Buyer,
                            m_Purpose = Purpose.Exporting,
                            m_Resource = item.m_Resource,
                            m_Data = item.m_Amount,
                            m_Priority = 128
                        });
                    }
                    else if (isVirtual && m_OutsideConnectionEntities.Length > 0)
                    {
                        int revenue = Mathf.RoundToInt(industrialPrice * (float)item.m_Amount);
                        Entity outsideConnection = m_OutsideConnectionEntities[m_Random.NextInt(0, m_OutsideConnectionEntities.Length)];
                        if (m_Storages.HasComponent(outsideConnection) &&
                            m_Resources.TryGetBuffer(outsideConnection, out DynamicBuffer<Game.Economy.Resources> ocResources) &&
                            m_TradeCosts.TryGetBuffer(outsideConnection, out DynamicBuffer<TradeCost> ocCosts) &&
                            m_TradeCosts.TryGetBuffer(item.m_Seller, out DynamicBuffer<TradeCost> sellerCosts))
                        {
                            TradeCost ocTradeCost = EconomyUtils.GetTradeCost(item.m_Resource, ocCosts);
                            ocTradeCost.m_BuyCost = math.lerp(ocTradeCost.m_BuyCost, 0f, 0.75f);
                            EconomyUtils.SetTradeCost(item.m_Resource, ocTradeCost, ocCosts, keepLastTime: true);

                            TradeCost sellerTradeCost = EconomyUtils.GetTradeCost(item.m_Resource, sellerCosts);
                            sellerTradeCost.m_SellCost = math.lerp(sellerTradeCost.m_SellCost, 0f, 0.75f);
                            EconomyUtils.SetTradeCost(item.m_Resource, sellerTradeCost, sellerCosts, keepLastTime: true);

                            revenue += (int)((float)item.m_Amount * ocTradeCost.m_BuyCost);
                            EconomyUtils.AddResources(Resource.Money, revenue, sellerResources);
                            EconomyUtils.AddResources(item.m_Resource, item.m_Amount, ocResources);
                        }
                    }

                    EconomyUtils.AddResources(item.m_Resource, -item.m_Amount, sellerResources);
                }

                remainingSpaceByTarget.Dispose();
            }
        }

        private const int UPDATE_INTERVAL = 16;

        private EntityQuery m_ExporterQuery;

        private EntityQuery m_OutsideConnectionQuery;

        private EntityQuery m_EconomyParameterQuery;

        private ComponentTypeSet m_PathfindTypes;

        private PathfindSetupSystem m_PathfindSetupSystem;

        private EndFrameBarrier m_EndFrameBarrier;

        private ResourceSystem m_ResourceSystem;

        private VehicleCapacitySystem m_VehicleCapacitySystem;

        private SimulationSystem m_SimulationSystem;

        private NativeQueue<ExportEvent> m_ExportQueue;

        public override int GetUpdateInterval(SystemUpdatePhase phase)
        {
            return UPDATE_INTERVAL;
        }

        protected override void OnCreate()
        {
            base.OnCreate();

            m_PathfindSetupSystem = World.GetOrCreateSystemManaged<PathfindSetupSystem>();
            m_EndFrameBarrier = World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_ResourceSystem = World.GetOrCreateSystemManaged<ResourceSystem>();
            m_VehicleCapacitySystem = World.GetOrCreateSystemManaged<VehicleCapacitySystem>();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();

            m_ExporterQuery = SystemAPI.QueryBuilder()
                .WithAll<ResourceExporter, TaxPayer, PropertyRenter, Game.Economy.Resources>()
                .WithAllRW<TripNeeded>()
                .WithNone<ResourceBuyer, Deleted, Temp>()
                .AddAdditionalQuery()
                .WithAll<ResourceExporter, Game.Economy.Resources, Game.Buildings.ResourceProducer, CityServiceUpkeep>()
                .WithAllRW<TripNeeded>()
                .WithNone<Deleted, Temp>()
                .Build();
            m_OutsideConnectionQuery = SystemAPI.QueryBuilder()
                .WithAll<Game.Companies.StorageCompany, Game.Objects.OutsideConnection, PrefabRef>()
                .WithAllRW<Game.Economy.Resources, TradeCost>()
                .WithNone<Deleted, Temp>()
                .Build();

            m_EconomyParameterQuery = GetEntityQuery(ComponentType.ReadOnly<EconomyParameterData>());
            m_PathfindTypes = new ComponentTypeSet(ComponentType.ReadWrite<PathInformation>(), ComponentType.ReadWrite<PathElement>());
            m_ExportQueue = new NativeQueue<ExportEvent>(Allocator.Persistent);

            RequireForUpdate(m_ExporterQuery);
            RequireForUpdate(m_EconomyParameterQuery);
        }

        protected override void OnDestroy()
        {
            m_ExportQueue.Dispose();
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            ExportJob exportJob = new ExportJob
            {
                m_EntityType = SystemAPI.GetEntityTypeHandle(),
                m_ResourceExporterType = SystemAPI.GetComponentTypeHandle<ResourceExporter>(true),
                m_TripType = SystemAPI.GetBufferTypeHandle<TripNeeded>(true),
                m_PathInformation = SystemAPI.GetComponentLookup<PathInformation>(true),
                m_StorageCompanies = SystemAPI.GetComponentLookup<Game.Companies.StorageCompany>(true),
                m_StorageCompanyDatas = SystemAPI.GetComponentLookup<StorageCompanyData>(true),
                m_OutsideConnections = SystemAPI.GetComponentLookup<Game.Objects.OutsideConnection>(true),
                m_PropertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(true),
                m_CargoTransportStations = SystemAPI.GetComponentLookup<Game.Buildings.CargoTransportStation>(true),
                m_ResourcePrefabs = m_ResourceSystem.GetPrefabs(),
                m_PrefabRefs = SystemAPI.GetComponentLookup<PrefabRef>(true),
                m_ResourceDatas = SystemAPI.GetComponentLookup<ResourceData>(true),
                m_StorageLimitDatas = SystemAPI.GetComponentLookup<StorageLimitData>(true),
                m_SpawnableBuildingDatas = SystemAPI.GetComponentLookup<SpawnableBuildingData>(true),
                m_BuildingDatas = SystemAPI.GetComponentLookup<BuildingData>(true),
                m_DeliveryTruckSelectData = m_VehicleCapacitySystem.GetDeliveryTruckSelectData(),
                m_DeliveryTrucks = SystemAPI.GetComponentLookup<Game.Vehicles.DeliveryTruck>(true),
                m_Resources = SystemAPI.GetBufferLookup<Game.Economy.Resources>(true),
                m_StorageTransferRequests = SystemAPI.GetBufferLookup<StorageTransferRequest>(true),
                m_GuestVehicles = SystemAPI.GetBufferLookup<GuestVehicle>(true),
                m_LayoutElements = SystemAPI.GetBufferLookup<LayoutElement>(true),
                m_PathfindTypes = m_PathfindTypes,
                m_ExportQueue = m_ExportQueue.AsParallelWriter(),
                m_PathfindQueue = m_PathfindSetupSystem.GetQueue(this, 64).AsParallelWriter(),
                m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                m_RandomSeed = RandomSeed.Next(),
                m_Owners = SystemAPI.GetComponentLookup<Owner>(true),
                m_InstalledUpgrades = SystemAPI.GetBufferLookup<InstalledUpgrade>(true),
            };
            Dependency = JobChunkExtensions.ScheduleParallel(exportJob, m_ExporterQuery, Dependency);
            m_ResourceSystem.AddPrefabsReader(Dependency);
            m_EndFrameBarrier.AddJobHandleForProducer(Dependency);
            m_PathfindSetupSystem.AddQueueWriter(Dependency);

            NativeArray<Entity> outsideConnectionEntities = m_OutsideConnectionQuery.ToEntityArray(Allocator.TempJob);
            HandleExportsJob handleExportsJob = new HandleExportsJob
            {
                m_OutsideConnectionEntities = outsideConnectionEntities,
                m_Resources = SystemAPI.GetBufferLookup<Game.Economy.Resources>(false),
                m_Trips = SystemAPI.GetBufferLookup<TripNeeded>(false),
                m_ResourceDatas = SystemAPI.GetComponentLookup<ResourceData>(true),
                m_Storages = SystemAPI.GetComponentLookup<Game.Companies.StorageCompany>(true),
                m_StorageCompanyDatas = SystemAPI.GetComponentLookup<StorageCompanyData>(true),
                m_OutsideConnections = SystemAPI.GetComponentLookup<Game.Objects.OutsideConnection>(true),
                m_PropertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(true),
                m_CargoTransportStations = SystemAPI.GetComponentLookup<Game.Buildings.CargoTransportStation>(true),
                m_PrefabRefs = SystemAPI.GetComponentLookup<PrefabRef>(true),
                m_StorageLimitDatas = SystemAPI.GetComponentLookup<StorageLimitData>(true),
                m_SpawnableBuildingDatas = SystemAPI.GetComponentLookup<SpawnableBuildingData>(true),
                m_BuildingDatas = SystemAPI.GetComponentLookup<BuildingData>(true),
                m_OutsideConnectionDatas = SystemAPI.GetComponentLookup<OutsideConnectionData>(true),
                m_DeliveryTrucks = SystemAPI.GetComponentLookup<Game.Vehicles.DeliveryTruck>(true),
                m_StorageTransferRequests = SystemAPI.GetBufferLookup<StorageTransferRequest>(true),
                m_GuestVehicles = SystemAPI.GetBufferLookup<GuestVehicle>(true),
                m_LayoutElements = SystemAPI.GetBufferLookup<LayoutElement>(true),
                m_TradeCosts = SystemAPI.GetBufferLookup<TradeCost>(false),
                m_ResourcePrefabs = m_ResourceSystem.GetPrefabs(),
                m_ExportQueue = m_ExportQueue,
                m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer(),
                m_FrameIndex = m_SimulationSystem.frameIndex,
                m_Random = RandomSeed.Next().GetRandom(UnityEngine.Random.Range(0, int.MaxValue)),
                m_Owners = SystemAPI.GetComponentLookup<Owner>(true),
                m_InstalledUpgrades = SystemAPI.GetBufferLookup<InstalledUpgrade>(true),
            };
            Dependency = IJobExtensions.Schedule(handleExportsJob, Dependency);
            m_ResourceSystem.AddPrefabsReader(Dependency);
            m_EndFrameBarrier.AddJobHandleForProducer(Dependency);
        }
    }
}