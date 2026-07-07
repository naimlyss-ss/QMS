using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace qms_amendmentrequestupdate
{
    public class ApplyAmendment : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            try
            {
                if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is Entity target))
                    return;

                if (target.LogicalName != "qms_amendmentrequest" || !target.Contains("qms_amendmentstatus"))
                    return;

                var status = target.GetAttributeValue<OptionSetValue>("qms_amendmentstatus");
                if (status == null || status.Value != 2) // Status 2 = Approved
                    return;

                Guid amendmentId = target.Id;

                Entity amendment = service.Retrieve(
                    "qms_amendmentrequest",
                    amendmentId,
                    new ColumnSet("qms_application", "qms_isfirstamendment"));

                EntityReference applicationRef = amendment.GetAttributeValue<EntityReference>("qms_application");
                if (applicationRef == null)
                    return;

                EntityCollection details = GetAmendmentDetails(service, amendmentId);

                bool hasDateChange = details.Entities.Any(detail =>
                    string.Equals(detail.GetAttributeValue<string>("qms_name"), "Date", StringComparison.OrdinalIgnoreCase));

                bool hasRoomChange = details.Entities.Any(detail =>
                    !string.Equals(detail.GetAttributeValue<string>("qms_name"), "Date", StringComparison.OrdinalIgnoreCase));

                bool shouldCreateTransaction = hasDateChange || hasRoomChange;

                // 1. Calculate and update expected Application room counts
                UpdateApplicationRoomCounts(service, applicationRef.Id, details, tracing);

                // 2. Process updates within the flag boundary
                try
                {
                    if (!context.SharedVariables.Contains("AmendmentApplying"))
                        context.SharedVariables["AmendmentApplying"] = true;

                    DateTime? newStartDate = null;
                    var petRoomUpdates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                    foreach (Entity detail in details.Entities)
                    {
                        string name = detail.GetAttributeValue<string>("qms_name");
                        string intendedData = detail.GetAttributeValue<string>("qms_intendeddata");

                        if (string.IsNullOrEmpty(name))
                            continue;

                        if (name.Equals("Date", StringComparison.OrdinalIgnoreCase))
                        {
                            if (DateTime.TryParse(intendedData, out DateTime parsedDate))
                            {
                                newStartDate = parsedDate;
                                UpdateApplicationDate(service, applicationRef.Id, parsedDate);
                            }
                            continue;
                        }

                        // Collect pet room updates to process against bookings in bulk
                        petRoomUpdates[name] = intendedData;
                        UpdatePetRoomType(service, applicationRef.Id, name, intendedData);
                    }

                    // 3. Update existing bookings in-place instead of deleting them
                    if (hasDateChange || hasRoomChange)
                    {
                        UpdateExistingBookings(service, applicationRef.Id, newStartDate, petRoomUpdates, tracing);
                    }

                    if (shouldCreateTransaction)
                    {
                        CreateAmendmentTransaction(service, amendment, applicationRef.Id, hasRoomChange, hasDateChange);
                    }
                }
                finally
                {
                    if (context.SharedVariables.Contains("AmendmentApplying"))
                        context.SharedVariables.Remove("AmendmentApplying");
                }
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException(ex.Message, ex);
            }
        }

        private void UpdateExistingBookings(IOrganizationService service, Guid applicationId, DateTime? newStartDate, Dictionary<string, string> petRoomUpdates, ITracingService tracing)
        {
            // Fetch current bookings for this application
            QueryExpression query = new QueryExpression("qms_booking")
            {
                ColumnSet = new ColumnSet("qms_bookingid", "qms_pet", "qms_room")
            };
            query.Criteria.AddCondition("qms_application", ConditionOperator.Equal, applicationId);
            EntityCollection currentBookings = service.RetrieveMultiple(query);

            if (currentBookings.Entities.Count == 0) return;

            // Resolve dates if a date shift happened
            DateTime? newEndDate = null;
            if (newStartDate.HasValue)
            {
                Entity application = service.Retrieve("qms_application", applicationId, new ColumnSet("qms_quarantineduration"));
                int duration = application.GetAttributeValue<int?>("qms_quarantineduration") ?? 0;
                newEndDate = newStartDate.Value.AddDays(duration);
            }

            // If room properties changed, fetch available spaces to execute an in-place hot swap
            List<RoomSlot> availablePool = null;
            if (petRoomUpdates.Any())
            {
                availablePool = GetAvailableRoomsPool(service, applicationId);
            }

            foreach (Entity booking in currentBookings.Entities)
            {
                Entity updateBooking = new Entity("qms_booking", booking.Id);
                bool isModified = false;

                // Apply date change dynamically
                if (newStartDate.HasValue && newEndDate.HasValue)
                {
                    updateBooking["qms_startdate"] = newStartDate.Value;
                    updateBooking["qms_enddate"] = newEndDate.Value;
                    isModified = true;
                }

                // Apply room type change dynamically
                EntityReference petRef = booking.GetAttributeValue<EntityReference>("qms_pet");
                if (petRef != null && petRoomUpdates.TryGetValue(petRef.Name, out string newRoomTypeStr) && availablePool != null)
                {
                    // Map string literal to species category string structure expected by custom API logic ("Dog"/"Cat")
                    string lookupType = (newRoomTypeStr.Contains("Cattery")) ? "Cat" : "Dog";

                    var alternativeRoom = availablePool.FirstOrDefault(r =>
                        r.RoomType.Equals(lookupType, StringComparison.OrdinalIgnoreCase) && r.Remaining > 0);

                    if (alternativeRoom != null)
                    {
                        updateBooking["qms_room"] = new EntityReference("qms_room", alternativeRoom.RoomId);
                        alternativeRoom.Remaining--; // Deduct tracking capacity assignment
                        isModified = true;
                    }
                    else
                    {
                        tracing.Trace($"Warning: In-place assignment capacity full for pet reference: {petRef.Name}. Leaving original room.");
                    }
                }

                if (isModified)
                {
                    service.Update(updateBooking);
                }
            }
        }

        private List<RoomSlot> GetAvailableRoomsPool(IOrganizationService service, Guid applicationId)
        {
            OrganizationRequest req = new OrganizationRequest("qms_getavailablerooms") { ["ApplicationId"] = applicationId };
            OrganizationResponse resp = service.Execute(req);

            if (!resp.Results.Contains("AvailableRooms") || resp["AvailableRooms"] == null) return new List<RoomSlot>();

            var roomGroups = JsonConvert.DeserializeObject<List<RoomGroup>>(resp["AvailableRooms"].ToString());
            if (roomGroups == null) return new List<RoomSlot>();

            var allRoomIds = roomGroups.SelectMany(g => g.AvailableRooms).Select(r => Guid.Parse(r.RoomId)).Distinct().ToArray();
            var rooms = new List<RoomSlot>();

            if (allRoomIds.Any())
            {
                QueryExpression roomQuery = new QueryExpression("qms_room") { ColumnSet = new ColumnSet("qms_capacity") };
                roomQuery.Criteria.AddCondition("qms_roomid", ConditionOperator.In, allRoomIds.Cast<object>().ToArray());
                var detailsMap = service.RetrieveMultiple(roomQuery).Entities.ToDictionary(r => r.Id, r => r);

                foreach (var group in roomGroups)
                {
                    foreach (var r in group.AvailableRooms)
                    {
                        Guid rId = Guid.Parse(r.RoomId);
                        if (!detailsMap.TryGetValue(rId, out Entity roomEntity)) continue;

                        int cap = roomEntity.GetAttributeValue<int>("qms_capacity");
                        rooms.Add(new RoomSlot { RoomId = rId, Remaining = cap, RoomType = group.RoomType });
                    }
                }
            }
            return rooms;
        }

        private EntityCollection GetAmendmentDetails(IOrganizationService service, Guid amendmentId)
        {
            QueryExpression query = new QueryExpression("qms_amendmentdetail") { ColumnSet = new ColumnSet("qms_name", "qms_intendeddata") };
            query.Criteria.AddCondition("qms_amendment", ConditionOperator.Equal, amendmentId);
            return service.RetrieveMultiple(query);
        }

        private void UpdateApplicationDate(IOrganizationService service, Guid applicationId, DateTime date)
        {
            Entity application = new Entity("qms_application", applicationId) { ["qms_actualarrivaldate"] = date };
            service.Update(application);
        }

        private void UpdatePetRoomType(IOrganizationService service, Guid applicationId, string petName, string intendedData)
        {
            QueryExpression query = new QueryExpression("qms_pets") { ColumnSet = new ColumnSet("qms_name") };
            query.Criteria.AddCondition("qms_application", ConditionOperator.Equal, applicationId);
            query.Criteria.AddCondition("qms_name", ConditionOperator.Equal, petName);

            EntityCollection pets = service.RetrieveMultiple(query);
            foreach (Entity pet in pets.Entities)
            {
                Entity update = new Entity("qms_pets", pet.Id) { ["qms_roomtype"] = GetRoomTypeOption(intendedData) };
                service.Update(update);
            }
        }

        private void CreateAmendmentTransaction(IOrganizationService service, Entity amendment, Guid applicationId, bool hasRoomChange, bool hasDateChange)
        {
            bool isFirstAmendment = amendment.GetAttributeValue<bool>("qms_isfirstamendment");

            Entity application = service.Retrieve(
                "qms_application",
                applicationId,
                new ColumnSet("qms_arrivaldate", "qms_actualarrivaldate", "qms_quarantineduration"));

            DateTime arrivalDate = application.GetAttributeValue<DateTime?>("qms_arrivaldate")
                ?? application.GetAttributeValue<DateTime?>("qms_actualarrivaldate")
                ?? throw new InvalidPluginExecutionException("Application arrival date is missing.");

            int daysBeforeArrival = (arrivalDate.Date - DateTime.UtcNow.Date).Days;
            bool isAmendmentFeeFree = isFirstAmendment || daysBeforeArrival > 30;

            int quarantineDays = application.GetAttributeValue<int?>("qms_quarantineduration") ?? 0;
            if (quarantineDays <= 0)
                throw new InvalidPluginExecutionException("Application quarantine duration must be greater than zero.");

            DateTime actualArrivalDate = application.GetAttributeValue<DateTime?>("qms_actualarrivaldate") ?? arrivalDate;
            int remainingDays = (int)(actualArrivalDate.AddDays(quarantineDays).Date - DateTime.UtcNow.Date).TotalDays;
            if (remainingDays < 1) remainingDays = 1;

            Entity transaction = new Entity("qms_transaction");
            transaction["qms_application"] = new EntityReference("qms_application", applicationId);
            transaction["qms_paymentstatus"] = new OptionSetValue(0);

            Guid transactionId = service.Create(transaction);
            decimal grandTotal = 0m;

            if (hasRoomChange) CreateAmendmentTransactionItem(service, transactionId, "AMEROO", 1, remainingDays, ref grandTotal);
            if (hasDateChange) CreateAmendmentTransactionItem(service, transactionId, "AMEDAT", 1, 1, ref grandTotal);
            if (!isAmendmentFeeFree) CreateAmendmentTransactionItem(service, transactionId, "AMEFEE", 1, 1, ref grandTotal);

            Entity updateTransaction = new Entity("qms_transaction", transactionId) { ["qms_totalamount"] = new Money(grandTotal) };
            service.Update(updateTransaction);
        }

        private void CreateAmendmentTransactionItem(IOrganizationService service, Guid transactionId, string feeCode, int quantity, int numberOfDays, ref decimal grandTotal)
        {
            QueryExpression feeQuery = new QueryExpression("qms_feemaster") { ColumnSet = new ColumnSet("qms_feemasterid", "qms_feename", "qms_amount", "qms_taxmaster") };
            feeQuery.Criteria.AddCondition("qms_feecode", ConditionOperator.Equal, feeCode);

            EntityCollection fees = service.RetrieveMultiple(feeQuery);
            Entity feeMaster = fees.Entities.Count > 0 ? fees.Entities[0] : null;
            if (feeMaster == null) throw new InvalidPluginExecutionException($"Fee master not found for code {feeCode}.");

            string feeName = feeMaster.GetAttributeValue<string>("qms_feename");
            decimal feeAmount = feeMaster.GetAttributeValue<Money>("qms_amount")?.Value ?? 0m;
            EntityReference taxRef = feeMaster.GetAttributeValue<EntityReference>("qms_taxmaster");

            decimal taxRate = 0m;
            if (taxRef != null)
            {
                Entity taxMaster = service.Retrieve("qms_taxmaster", taxRef.Id, new ColumnSet("qms_rate"));
                taxRate = taxMaster.GetAttributeValue<decimal?>("qms_rate") ?? 0m;
            }

            decimal subtotal = feeAmount * quantity * numberOfDays;
            decimal taxAmount = subtotal * taxRate / 100m;
            decimal totalAmount = subtotal + taxAmount;

            Entity transactionItem = new Entity("qms_transactionitem")
            {
                ["qms_transaction"] = new EntityReference("qms_transaction", transactionId),
                ["qms_feemaster"] = feeMaster.ToEntityReference(),
                ["qms_feename"] = feeName,
                ["qms_amount"] = new Money(feeAmount),
                ["qms_quantity"] = quantity,
                ["qms_taxmaster"] = taxRef,
                ["qms_taxrate"] = taxRate,
                ["qms_taxamount"] = new Money(taxAmount),
                ["qms_totalamount"] = new Money(totalAmount),
                ["qms_numberofdays"] = numberOfDays
            };
            service.Create(transactionItem);
            grandTotal += totalAmount;
        }

        private void UpdateApplicationRoomCounts(IOrganizationService service, Guid applicationId, EntityCollection amendmentDetails, ITracingService tracing)
        {
            QueryExpression query = new QueryExpression("qms_pets") { ColumnSet = new ColumnSet("qms_name", "qms_species", "qms_roomtype") };
            query.Criteria.AddCondition("qms_application", ConditionOperator.Equal, applicationId);
            EntityCollection pets = service.RetrieveMultiple(query);

            int kennelAircon = 0, kennelFan = 0, catteryAirconCatCount = 0, catteryFanCatCount = 0;

            foreach (var pet in pets.Entities)
            {
                string petName = pet.GetAttributeValue<string>("qms_name");
                int roomType = pet.GetAttributeValue<OptionSetValue>("qms_roomtype")?.Value ?? 0;

                foreach (Entity detail in amendmentDetails.Entities)
                {
                    string amendmentName = detail.GetAttributeValue<string>("qms_name");
                    if (string.Equals(amendmentName, "Date", StringComparison.OrdinalIgnoreCase)) continue;

                    if (string.Equals(petName?.Trim(), amendmentName?.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        roomType = GetRoomTypeOption(detail.GetAttributeValue<string>("qms_intendeddata")).Value;
                        break;
                    }
                }

                CountRoom(roomType, ref kennelAircon, ref kennelFan, ref catteryAirconCatCount, ref catteryFanCatCount);
            }

            Entity application = new Entity("qms_application", applicationId)
            {
                ["qms_kennelaircon"] = kennelAircon,
                ["qms_kennelfan"] = kennelFan,
                ["qms_catteryaircon"] = (catteryAirconCatCount + 2) / 3,
                ["qms_catteryfan"] = (catteryFanCatCount + 2) / 3
            };
            service.Update(application);
        }

        private void CountRoom(int roomType, ref int kennelAircon, ref int kennelFan, ref int catteryAirconCatCount, ref int catteryFanCatCount)
        {
            switch (roomType)
            {
                case 1: kennelAircon++; break;
                case 2: kennelFan++; break;
                case 3: catteryAirconCatCount++; break;
                case 4: catteryFanCatCount++; break;
            }
        }

        private OptionSetValue GetRoomTypeOption(string roomType)
        {
            switch (roomType)
            {
                case "Airconditioned Kennel Room": return new OptionSetValue(1);
                case "Fan-fitted Kennel Room": return new OptionSetValue(2);
                case "Airconditioned Cattery Room": return new OptionSetValue(3);
                case "Fan-fitted Cattery Room": return new OptionSetValue(4);
                default: throw new InvalidPluginExecutionException($"Unknown room type: {roomType}");
            }
        }

        public class RoomGroup { public string RoomType { get; set; } public List<RoomItem> AvailableRooms { get; set; } }
        public class RoomItem { public string RoomId { get; set; } }
        public class RoomSlot { public Guid RoomId { get; set; } public int Remaining { get; set; } public string RoomType { get; set; } }
    }
}