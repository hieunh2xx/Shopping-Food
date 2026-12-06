using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using ShoppingFood.Application.Features.GroupOrders;
using ShoppingFood.Application.Interfaces;
using ShoppingFood.Application.Services;
using ShoppingFood.Core.Interfaces;
using ShoppingFood.Domain.Context;
using ShoppingFood.Domain.Enums;
using ShoppingFood.Domain.Models;
using ShoppingFood.Dto.GroupOrders;

namespace ShoppingFood.Tests.Features.GroupOrders
{
    /// <summary>Covers remaining UTC001-UTC021 cases from Report5.1 GroupOrders sheet.</summary>
    public class GroupOrderReportAlignmentTests : IDisposable
    {
        private const decimal StartBalance = 200_000m;
        private const decimal ItemPrice = 45_000m;

        private readonly ShoppingFoodContext _db;
        private readonly GroupOrderManager _manager;
        private readonly WalletSettlementFake _settlement;
        private readonly IUnitOfWork _uow = Mock.Of<IUnitOfWork>();
        private readonly Guid _campusId = Guid.NewGuid();
        private readonly Guid _buildingId = Guid.NewGuid();
        private readonly Guid _restaurantId = Guid.NewGuid();
        private readonly Guid _productId = Guid.NewGuid();
        private readonly List<Guid> _users = new();

        public GroupOrderReportAlignmentTests()
        {
            var options = new DbContextOptionsBuilder<ShoppingFoodContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            _db = new ShoppingFoodContext(options);
            _settlement = new WalletSettlementFake(_db);
            _manager = new GroupOrderManager(_db, _settlement);
            Seed();
        }

        public void Dispose() => _db.Dispose();

        private void Seed()
        {
            _db.Campuses.Add(new Campus
            {
                Id = _campusId, Code = "TEST", Name = "Test Campus", ShortName = "TC", Address = "FPT",
                MinGroupMembers = 3, MaxGroupMembers = 10, GroupBaseShippingFee = 15_000m,
                LobbySurchargePerMember = 3_000m, RoomSurchargePerMember = 8_000m, SingleRoomDeliveryFee = 25_000m,
                IsActive = true
            });
            _db.CampusBuildings.Add(new CampusBuilding
            {
                Id = _buildingId, CampusId = _campusId, Code = "DOM-A", Name = "KTX Dom A", ShortName = "Dom A",
                BuildingType = CampusBuildingType.Dormitory, AllowRoomDelivery = true, IsActive = true
            });

            var ownerUserId = Guid.NewGuid();
            var ownerProfileId = Guid.NewGuid();
            _db.Users.Add(new User { Id = ownerUserId, UserName = "owner", Phone = "0900000000" });
            _db.UserProfiles.Add(new UserProfile { Id = ownerProfileId, UserAccountId = ownerUserId, FullName = "Chủ quán", Role = UserRole.Seller });
            _db.RestaurantProfiles.Add(new RestaurantProfile
            {
                Id = _restaurantId, OwnerId = ownerProfileId, RestaurantName = "Cơm tấm 7Q", Address = "FPT",
                Status = RestaurantStatus.Active, DeliveryType = DeliveryType.PlatformDelivery
            });
            var categoryId = Guid.NewGuid();
            _db.MenuCategories.Add(new MenuCategory { Id = categoryId, RestaurantId = _restaurantId, Title = "Cơm" });
            _db.Products.Add(new Product
            {
                Id = _productId, RestaurantId = _restaurantId, ItemName = "Cơm tấm sườn", Price = ItemPrice,
                Status = ProductStatus.Approved, StockStatus = StockStatus.InStock, CategoryId = categoryId
            });

            for (var i = 1; i <= 10; i++)
            {
                var id = Guid.NewGuid();
                _users.Add(id);
                _db.Users.Add(new User { Id = id, UserName = $"sv{i}", Phone = $"09880000{i:00}" });
                _db.UserProfiles.Add(new UserProfile { Id = Guid.NewGuid(), UserAccountId = id, FullName = $"Sinh viên {i}", Role = UserRole.Customer });
                _db.Wallets.Add(new Wallet { Id = Guid.NewGuid(), OwnerType = WalletOwnerType.Customer, OwnerId = id, Balance = StartBalance });
            }
            _db.SaveChanges();
        }

        private List<GroupOrderItemInput> OneDish() => new() { new GroupOrderItemInput { ProductId = _productId, Quantity = 1 } };

        private CreateGroupOrderCommand ValidCreateCommand(string deliveryMode = "Room", string? roomNumber = "A101", int duration = 30) => new()
        {
            CurrentUserId = _users[0],
            CampusId = _campusId,
            BuildingId = _buildingId,
            RestaurantId = _restaurantId,
            DeliveryMode = deliveryMode,
            PaymentMode = "Individual",
            RoomNumber = roomNumber,
            DurationMinutes = duration,
            Items = OneDish()
        };

        private (Guid UserId, Guid ShipperProfileId) AddShipper(string name)
        {
            var userId = Guid.NewGuid();
            var profileId = Guid.NewGuid();
            var shipperId = Guid.NewGuid();
            _db.Users.Add(new User { Id = userId, UserName = name, Phone = "0911111111" });
            _db.UserProfiles.Add(new UserProfile { Id = profileId, UserAccountId = userId, FullName = name, Role = UserRole.Shipper });
            _db.ShipperProfiles.Add(new ShipperProfile { Id = shipperId, UserProfileId = profileId, ShipperApplicationId = Guid.NewGuid() });
            _db.SaveChanges();
            return (userId, shipperId);
        }

        private async Task<(Guid OrderId, Guid GroupId, List<Guid> MemberIds)> CreateSubmittedThreeMemberOrderAsync()
        {
            var create = await new CreateGroupOrderHandler(_db, _manager, _uow).Handle(ValidCreateCommand(), default);
            var group = (GroupOrderDetailDto)create.Data!;
            for (var i = 1; i < 3; i++)
            {
                await new JoinGroupOrderHandler(_db, _manager, _uow).Handle(new JoinGroupOrderCommand
                {
                    CurrentUserId = _users[i], GroupOrderId = group.Id, RoomNumber = $"A10{i + 1}", Items = OneDish()
                }, default);
            }
            for (var i = 0; i < 3; i++)
            {
                await new PayGroupOrderHandler(_db, _manager, _uow, _settlement).Handle(new PayGroupOrderCommand
                {
                    CurrentUserId = _users[i], GroupOrderId = group.Id
                }, default);
            }
            var submit = await new SubmitGroupOrderHandler(_db, _manager, _uow, _settlement).Handle(new SubmitGroupOrderCommand
            {
                CurrentUserId = _users[0], GroupOrderId = group.Id
            }, default);
            var detail = (GroupOrderDetailDto)submit.Data!;
            return (detail.OrderId!.Value, detail.Id, detail.Members.Select(m => m.Id).ToList());
        }

        [Fact]
        public async Task Create_UTC001_NullUser_Returns401()
        {
            var cmd = ValidCreateCommand();
            cmd.CurrentUserId = null;
            var res = await new CreateGroupOrderHandler(_db, _manager, _uow).Handle(cmd, default);
            res.Code.Should().Be(401);
            res.Message.Should().Be("Vui lòng đăng nhập để tạo phòng gom đơn.");
        }

        [Fact]
        public async Task Create_UTC002_InvalidDeliveryMode_Returns400()
        {
            var res = await new CreateGroupOrderHandler(_db, _manager, _uow).Handle(ValidCreateCommand("Drone"), default);
            res.Code.Should().Be(400);
            res.Message.Should().Be("Hình thức giao không hợp lệ.");
        }

        [Fact]
        public async Task Create_UTC003_MissingCampus_Returns404()
        {
            var cmd = ValidCreateCommand();
            cmd.CampusId = Guid.NewGuid();
            var res = await new CreateGroupOrderHandler(_db, _manager, _uow).Handle(cmd, default);
            res.Code.Should().Be(404);
            res.Message.Should().Be("Không tìm thấy trường hoặc trường đang tạm ngưng gom đơn.");
        }

        [Fact]
        public async Task Create_UTC004_RoomDeliveryWithoutRoomNumber_Returns400()
        {
            var res = await new CreateGroupOrderHandler(_db, _manager, _uow).Handle(ValidCreateCommand("Room", ""), default);
            res.Code.Should().Be(400);
            res.Message.Should().Be("Giao tận phòng cần nhập số phòng của bạn.");
        }

        [Fact]
        public async Task Create_UTC005_LobbyWithShortDuration_ClampsToMinimumAndReturns200()
        {
            var res = await new CreateGroupOrderHandler(_db, _manager, _uow).Handle(ValidCreateCommand("Lobby", null, 5), default);
            res.Code.Should().Be(200, res.Message);
            var dto = (GroupOrderDetailDto)res.Data!;
            (dto.ExpiresAt - DateTime.UtcNow).TotalMinutes.Should().BeGreaterThanOrEqualTo(14);
        }

        [Fact]
        public async Task Join_UTC007_NullUser_Returns401()
        {
            var res = await new JoinGroupOrderHandler(_db, _manager, _uow).Handle(new JoinGroupOrderCommand
            {
                CurrentUserId = null, GroupOrderId = Guid.NewGuid(), Items = OneDish()
            }, default);
            res.Code.Should().Be(401);
            res.Message.Should().Be("Vui lòng đăng nhập để tham gia gom đơn.");
        }

        [Fact]
        public async Task Join_UTC008_MissingGroup_Returns404()
        {
            var res = await new JoinGroupOrderHandler(_db, _manager, _uow).Handle(new JoinGroupOrderCommand
            {
                CurrentUserId = _users[1], GroupOrderId = Guid.NewGuid(), RoomNumber = "A102", Items = OneDish()
            }, default);
            res.Code.Should().Be(404);
            res.Message.Should().Be("Không tìm thấy phòng gom đơn.");
        }

        [Fact]
        public async Task Join_UTC009_SubmittedGroup_Returns400()
        {
            var (_, groupId, _) = await CreateSubmittedThreeMemberOrderAsync();
            var res = await new JoinGroupOrderHandler(_db, _manager, _uow).Handle(new JoinGroupOrderCommand
            {
                CurrentUserId = _users[3], GroupOrderId = groupId, RoomNumber = "A104", Items = OneDish()
            }, default);
            res.Code.Should().Be(400);
            res.Message.Should().Be("Phòng gom đơn đã chốt, không thể thay đổi.");
        }

        [Fact]
        public async Task Join_UTC010_TenthMemberReachesMaxMembers_Returns200()
        {
            var create = await new CreateGroupOrderHandler(_db, _manager, _uow).Handle(ValidCreateCommand(), default);
            var group = (GroupOrderDetailDto)create.Data!;
            var joinHandler = new JoinGroupOrderHandler(_db, _manager, _uow);

            for (var i = 1; i <= 8; i++)
            {
                var r = await joinHandler.Handle(new JoinGroupOrderCommand
                {
                    CurrentUserId = _users[i], GroupOrderId = group.Id, RoomNumber = $"A10{i + 1}", Items = OneDish()
                }, default);
                r.Code.Should().Be(200, r.Message);
            }

            var tenth = await joinHandler.Handle(new JoinGroupOrderCommand
            {
                CurrentUserId = _users[9], GroupOrderId = group.Id, RoomNumber = "A110", Items = OneDish()
            }, default);
            tenth.Code.Should().Be(200, tenth.Message);
            ((GroupOrderDetailDto)tenth.Data!).Members.Should().HaveCount(10);
        }

        [Fact]
        public async Task GetForOrders_UTC012_NullUser_Returns401()
        {
            var res = await new GetGroupOrdersForOrdersHandler(_db).Handle(
                new GetGroupOrdersForOrdersQuery { CurrentUserId = null, OrderIds = new() { Guid.NewGuid() } }, default);
            res.Code.Should().Be(401);
            res.Message.Should().Be("Vui lòng đăng nhập.");
        }

        [Fact]
        public async Task GetForOrders_UTC013_EmptyOrderIds_ReturnsEmptyList200()
        {
            var res = await new GetGroupOrdersForOrdersHandler(_db).Handle(
                new GetGroupOrdersForOrdersQuery { CurrentUserId = _users[0], OrderIds = new() }, default);
            res.Code.Should().Be(200);
            ((List<GroupOrderForOrderDto>)res.Data!).Should().BeEmpty();
        }

        [Fact]
        public async Task GetForOrders_UTC014_UnassignedShipper_ReturnsEmptyList200()
        {
            var (orderId, _, _) = await CreateSubmittedThreeMemberOrderAsync();
            var (unassignedShipper, _) = AddShipper("shipper_unassigned");

            var res = await new GetGroupOrdersForOrdersHandler(_db).Handle(
                new GetGroupOrdersForOrdersQuery { CurrentUserId = unassignedShipper, OrderIds = new() { orderId } }, default);
            res.Code.Should().Be(200);
            ((List<GroupOrderForOrderDto>)res.Data!).Should().BeEmpty();
        }

        [Fact]
        public async Task MarkDelivered_UTC017_NullUser_Returns401()
        {
            var res = await new MarkGroupPortionDeliveredHandler(_db, _manager).Handle(
                new MarkGroupPortionDeliveredCommand { CurrentUserId = null, GroupOrderId = Guid.NewGuid(), MemberId = Guid.NewGuid() }, default);
            res.Code.Should().Be(401);
            res.Message.Should().Be("Vui lòng đăng nhập.");
        }

        [Fact]
        public async Task MarkDelivered_UTC018_MissingGroup_Returns404()
        {
            var (shipperUser, _) = AddShipper("shipper1");
            var res = await new MarkGroupPortionDeliveredHandler(_db, _manager).Handle(
                new MarkGroupPortionDeliveredCommand { CurrentUserId = shipperUser, GroupOrderId = Guid.NewGuid(), MemberId = Guid.NewGuid() }, default);
            res.Code.Should().Be(404);
            res.Message.Should().Be("Không tìm thấy đơn gom.");
        }

        [Fact]
        public async Task MarkDelivered_UTC020_LastPortionDelivered_CompletesThreeOfThree()
        {
            var (orderId, groupId, memberIds) = await CreateSubmittedThreeMemberOrderAsync();
            var (shipperUser, shipperId) = AddShipper("shipper1");
            var order = await _db.Orders.SingleAsync(o => o.Id == orderId);
            order.ShipperId = shipperId;
            order.Status = OrderStatus.Shipping;
            await _db.SaveChangesAsync();

            var handler = new MarkGroupPortionDeliveredHandler(_db, _manager);
            string? lastMessage = null;
            int deliveredCount = 0;
            foreach (var mid in memberIds)
            {
                var res = await handler.Handle(new MarkGroupPortionDeliveredCommand
                {
                    CurrentUserId = shipperUser, GroupOrderId = groupId, MemberId = mid, Delivered = true
                }, default);
                res.Code.Should().Be(200, res.Message);
                lastMessage = res.Message;
                deliveredCount = ((GroupOrderForOrderDto)res.Data!).DeliveredCount;
            }

            lastMessage.Should().EndWith("3/3");
            deliveredCount.Should().Be(3);
        }

        private sealed class WalletSettlementFake : IPaymentSettlementService
        {
            private readonly ShoppingFoodContext _db;
            public WalletSettlementFake(ShoppingFoodContext db) => _db = db;
            public Task<PlatformFinanceConfig> GetConfigAsync() => Task.FromResult(new PlatformFinanceConfig { CommissionRate = 0.1m });
            public (decimal ItemsSubtotal, decimal PlatformCommission, decimal SellerPayout, decimal ShipperEarning) CalculateSplit(
                decimal totalAmount, decimal shippingFee, decimal shipperIncome, decimal commissionRate, bool isSelfDelivery = false, decimal? preservedItemsSubtotal = null)
            {
                var food = totalAmount - shippingFee;
                var commission = Math.Round(food * commissionRate, 0);
                return (preservedItemsSubtotal ?? food, commission, food - commission, shipperIncome);
            }
            public async Task<Wallet> GetOrCreateWalletAsync(WalletOwnerType ownerType, Guid ownerId)
                => await _db.Wallets.SingleAsync(w => w.OwnerType == ownerType && w.OwnerId == ownerId);
            public Task RecordTransactionAsync(Wallet wallet, FinancialTransactionType type, decimal amount, string description, Guid? referenceId = null, string? referenceType = null)
            {
                wallet.Balance += amount;
                return Task.CompletedTask;
            }
            public decimal ResolveCommissionRate(decimal globalRate, decimal? customRatePercent) => customRatePercent.HasValue ? customRatePercent.Value / 100m : globalRate;
            public Task<PaymentSession?> CreateTopUpSessionAsync(Guid userId, decimal amount) => throw new NotSupportedException();
            public Task<string?> ProcessCheckoutPaymentAsync(Order order, Guid? userId, string? cardLastFour = null, string? cardBrand = null, EWalletProvider? provider = null) => throw new NotSupportedException();
            public Task SettleOrderOnDeliveryAsync(Order order, ShipperProfile shipper) => throw new NotSupportedException();
            public Task SettleSelfDeliveryOrderAsync(Order order) => throw new NotSupportedException();
            public Task<string?> ProcessRefundAsync(Order order) => throw new NotSupportedException();
            public Task ConfirmPaymentSessionAsync(Guid sessionId) => throw new NotSupportedException();
            public Task<bool> ConfirmPaymentSessionByInvoiceAsync(string invoiceNumber, decimal? paidAmount = null, string? externalTransactionId = null, bool allowExpired = false) => throw new NotSupportedException();
            public Task ChargeSellerMaintenanceFeeAsync(Guid restaurantId, string description) => throw new NotSupportedException();
            public Task ProcessDueMaintenanceFeesAsync() => throw new NotSupportedException();
        }
    }
}
