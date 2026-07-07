var QMSCheckoutPicker = {

    applicationId: null,
    bookings: [],
    checkoutReason: "normal",

    init: async function () {

        try {
            var params = new URLSearchParams(window.location.search);
            this.applicationId = params.get("data");

            if (!this.applicationId) {
                throw new Error("Application Id missing.");
            }

            await this.loadBookings();
        }
        catch (e) {
            document.getElementById("bookingContainer").innerHTML =
                "<b>" + e.message + "</b>";
        }
    },

    // -----------------------------------
    // LOAD BOOKINGS
    // -----------------------------------
    loadBookings: async function () {

        try {
            var query =
                "?$select=qms_bookingid,qms_name,qms_startdate,qms_enddate" +
                "&$expand=qms_Room($select=qms_name)" +
                "&$filter=_qms_application_value eq " + this.applicationId +
                " and qms_bookingstatus eq 1";

            var result =
                await parent.Xrm.WebApi.retrieveMultipleRecords(
                    "qms_booking",
                    query
                );

            this.bookings = result.entities || [];
            this.render();
        }
        catch (e) {
            document.getElementById("bookingContainer").innerHTML =
                "<b>" + e.message + "</b>";
        }
    },

    // -----------------------------------
    // RENDER TABLE
    // -----------------------------------
    render: function () {

        var container = document.getElementById("bookingContainer");
        container.innerHTML = "";

        if (this.bookings.length === 0) {
            container.innerHTML = "No active bookings found.";
            return;
        }

        var html =
            "<table>" +
            "<thead>" +
            "<tr>" +
            "<th>Select</th>" +
            "<th>Booking Name</th>" +
            "<th>Room</th>" +
            "<th>Start Date</th>" +
            "<th>End Date</th>" +
            "</tr>" +
            "</thead>" +
            "<tbody>";

        this.bookings.forEach(function (booking) {

            var roomName = booking.qms_Room ? booking.qms_Room.qms_name : "(No Room)";

            var start = booking.qms_startdate
                ? new Date(booking.qms_startdate).toLocaleString()
                : "";

            var end = booking.qms_enddate
                ? new Date(booking.qms_enddate).toLocaleString()
                : "";

            html +=
                "<tr>" +
                "<td><input type='checkbox' class='bookingCheck' value='" + booking.qms_bookingid + "' /></td>" +
                "<td>" + (booking.qms_name || "(No Name)") + "</td>" +
                "<td><strong>" + roomName + "</strong></td>" +
                "<td>" + start + "</td>" +
                "<td>" + end + "</td>" +
                "</tr>";
        });

        html += "</tbody></table>";

        container.innerHTML = html;

        // EVENTS
        document.querySelectorAll(".bookingCheck")
            .forEach(cb => cb.addEventListener("change", QMSCheckoutPicker.validate));

        document.getElementById("checkoutReason").addEventListener("change", (event) => {
            QMSCheckoutPicker.checkoutReason = event.target.value;
            QMSCheckoutPicker.validate();
        });

        document.getElementById("btnConfirm").onclick =
            QMSCheckoutPicker.confirm.bind(QMSCheckoutPicker);

        document.getElementById("btnCancel").onclick = function () {
            try {
                parent.Xrm.Navigation.closeDialog?.();
                return;
            } catch (e) {}

            try {
                parent.Xrm.Panel?.close?.();
                return;
            } catch (e) {}

            try { window.close(); } catch (e) {}
        };

        this.validate();
    },

    // -----------------------------------
    // VALIDATION
    // -----------------------------------
    validate: function () {
        var count = document.querySelectorAll(".bookingCheck:checked").length;
        document.getElementById("btnConfirm").disabled = count === 0;
    },

    // -----------------------------------
    // CREATE TRANSACTION (PASSED AWAY)
    // -----------------------------------
    createPassedAwayTransaction: async function (bookingId) {

        var booking = await parent.Xrm.WebApi.retrieveRecord(
            "qms_booking",
            bookingId,
            "?$select=qms_bookingid,qms_name,qms_startdate,qms_enddate" +
            "&$expand=qms_Room($select=qms_name,qms_roomtype,qms_ventilationtype)"
        );

        var normalizeValue = (v) => {
            if (v == null) return 0;
            var n = parseFloat(v);
            return Number.isFinite(n) ? n : 0;
        };

        var room = booking.qms_Room || null;
        var feeCode = this.roomToFeeCode(room);

        if (!feeCode) {
            throw new Error("Unable to determine fee code for booking " + bookingId);
        }

        var feeResult = await parent.Xrm.WebApi.retrieveMultipleRecords(
            "qms_feemaster",
            "?$select=qms_feemasterid,qms_feename,qms_amount" +
            "&$filter=qms_feecode eq '" + feeCode + "'" +
            "&$expand=qms_TaxMaster($select=qms_rate)"
        );

        if (!feeResult.entities.length) {
            throw new Error("Fee master not found for code " + feeCode);
        }

        var feeRec = feeResult.entities[0];

        var feeName = feeRec.qms_feename || "";
        var feeAmount = normalizeValue(feeRec.qms_amount);

        var taxRate = 0;
        if (feeRec.qms_TaxMaster && feeRec.qms_TaxMaster.qms_rate != null) {
            taxRate = parseFloat(feeRec.qms_TaxMaster.qms_rate) || 0;
        }

        var daysStayed = this.getDaysStayed(booking);
        if (daysStayed === 0) return;

        var subtotal = feeAmount * daysStayed;
        var taxAmount = subtotal * taxRate / 100;
        var totalAmount = subtotal + taxAmount;

        // CREATE TRANSACTION
        var transaction = {
            "qms_Application@odata.bind":
                "/qms_applications(" + this.applicationId + ")",

            qms_paymentstatus: 0,
        };

        var created = await parent.Xrm.WebApi.createRecord("qms_transaction", transaction);
        var transactionId = created.id;

        console.log({
            feeAmount,
            taxRate,
            taxAmount,
            totalAmount,
            daysStayed
        });

        // CREATE ITEM
        var transactionItem = {
            "qms_Transaction@odata.bind": "/qms_transactions(" + transactionId + ")",

            qms_feename: feeName,

            qms_amount: Number(feeAmount.toFixed(2)),
            qms_quantity: 1,

            qms_taxrate: Number(taxRate.toFixed(2)),
            qms_taxamount: Number(taxAmount.toFixed(2)),
            qms_totalamount: -Number(totalAmount.toFixed(2)),

            qms_numberofdays: daysStayed
        };

        await parent.Xrm.WebApi.createRecord("qms_transactionitem", transactionItem);

        // UPDATE TOTAL (NEGATIVE REFUND)
        await parent.Xrm.WebApi.updateRecord("qms_transaction", transactionId, {
            qms_totalamount: -Number(totalAmount.toFixed(2))
        });
    },

    // -----------------------------------
    // ROOM → FEE CODE
    // -----------------------------------
    roomToFeeCode: function (room) {

        if (!room) return null;

        var roomType = room.qms_roomtype;
        var ventilation = room.qms_ventilationtype;

        if (roomType === 1 && ventilation === 1) return "KENAIR";
        if (roomType === 1 && ventilation === 2) return "KENFAN";
        if (roomType === 2 && ventilation === 1) return "CATAIR";
        if (roomType === 2 && ventilation === 2) return "CATFAN";

        return null;
    },

    // -----------------------------------
    // DAYS CALCULATION
    // -----------------------------------
    getDaysStayed: function (booking) {

        if (!booking.qms_startdate) return 0;

        var today = new Date();
        var current = new Date(today.getFullYear(), today.getMonth(), today.getDate());

        var start = new Date(booking.qms_startdate);
        var startOnly = new Date(start.getFullYear(), start.getMonth(), start.getDate());

        var msPerDay = 1000 * 60 * 60 * 24;

        // If an end date exists, don't count past the original end date.
        var effectiveEnd = current;
        if (booking.qms_enddate) {
            var end = new Date(booking.qms_enddate);
            var endOnly = new Date(end.getFullYear(), end.getMonth(), end.getDate());
            if (endOnly < effectiveEnd) effectiveEnd = endOnly;
        }

        var diff = Math.ceil((effectiveEnd - startOnly) / msPerDay);
        return diff > 0 ? diff : 0;
    },

    getRemainingQuarantineDays: function (booking) {

        if (!booking.qms_enddate) return 0;

        var today = new Date();
        var current = new Date(today.getFullYear(), today.getMonth(), today.getDate());
        var end = new Date(booking.qms_enddate);
        var endOnly = new Date(end.getFullYear(), end.getMonth(), end.getDate());

        var diff = Math.ceil((endOnly - current) / (1000 * 60 * 60 * 24));

        return diff > 0 ? diff : 0;
    },

    // -----------------------------------
    // CONFIRM CHECKOUT
    // -----------------------------------
    confirm: async function () {

        try {
            var selected = document.querySelectorAll(".bookingCheck:checked");

            for (const item of selected) {

                if (this.checkoutReason === "passedAway") {
                    await this.createPassedAwayTransaction(item.value);
                }

                await parent.Xrm.WebApi.updateRecord("qms_booking", item.value, {
                    qms_bookingstatus: 3
                });
            }

            await parent.Xrm.Navigation.openAlertDialog({
                text: this.checkoutReason === "passedAway"
                    ? "Checked-out successfully. Refund transaction created."
                    : "Checked-out successfully."
            });

            window.close();
        }
        catch (e) {
            parent.Xrm.Navigation.openErrorDialog({
                message: e.message
            });
        }
    }
};

window.onload = function () {
    QMSCheckoutPicker.init();
};