var QMSBookingPicker = {

    applicationId: null,
    bookings: [],

    init: function () {

        var params = new URLSearchParams(window.location.search);
        this.applicationId = params.get("data");

        if (!this.applicationId) {

            document.getElementById("roomContainer").innerHTML =
                "Application Id missing";

            return;
        }

        this.loadBookings();
    },

    // --------------------------------------
    // LOAD BOOKINGS (ONLY STATUS = 0)
    // --------------------------------------
    loadBookings: async function () {

        try {

            var query =
                "?$select=qms_bookingid,qms_name,qms_startdate,qms_enddate" +
                "&$expand=qms_Room($select=qms_name)" +
                "&$filter=_qms_application_value eq " +
                this.applicationId +
                " and qms_bookingstatus eq 0";

            var result =
                await parent.Xrm.WebApi.retrieveMultipleRecords(
                    "qms_booking",
                    query
                );

            this.bookings = result.entities || [];

            this.render();

        }
        catch (e) {

            document.getElementById("roomContainer").innerHTML =
                "<b>" + e.message + "</b>";
        }
    },

    // --------------------------------------
    // RENDER TABLE (LIKE CHECKOUT PICKER)
    // --------------------------------------
    render: function () {

        var container = document.getElementById("roomContainer");
        container.innerHTML = "";

        if (this.bookings.length === 0) {
            container.innerHTML = "No pending bookings found.";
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

            var roomName =
                booking.qms_Room
                    ? booking.qms_Room.qms_name
                    : "(No Room)";

            var start =
                booking.qms_startdate
                    ? new Date(booking.qms_startdate).toLocaleString()
                    : "";

            var end =
                booking.qms_enddate
                    ? new Date(booking.qms_enddate).toLocaleString()
                    : "";

            html +=
                "<tr>" +

                "<td>" +
                "<input type='checkbox' class='bookingCheck' value='" +
                booking.qms_bookingid + "' />" +
                "</td>" +

                "<td>" +
                (booking.qms_name ? booking.qms_name : "(No Name)") +
                "</td>" +

                "<td><strong>" + roomName + "</strong></td>" +

                "<td>" + start + "</td>" +

                "<td>" + end + "</td>" +

                "</tr>";
        });

        html += "</tbody></table>";

        container.innerHTML = html;

        // events
        document.querySelectorAll(".bookingCheck")
            .forEach(function (cb) {
                cb.addEventListener(
                    "change",
                    QMSBookingPicker.validate
                );
            });

        document.getElementById("btnConfirm").onclick =
            QMSBookingPicker.confirm;

        document.getElementById("btnCancel").onclick = 
        function () {
            parent.Xrm.Navigation.closeDialog();
        };

        this.validate();
    },

    // --------------------------------------
    // VALIDATION
    // --------------------------------------
    validate: function () {

        var count =
            document.querySelectorAll(".bookingCheck:checked").length;

        document.getElementById("btnConfirm").disabled =
            count === 0;
    },

    // --------------------------------------
    // CONFIRM BOOKINGS (SET STATUS = 1)
    // --------------------------------------
    confirm: async function () {

        try {

            var selected =
                document.querySelectorAll(".bookingCheck:checked");

            for (const item of selected) {

                await parent.Xrm.WebApi.updateRecord(
                    "qms_booking",
                    item.value,
                    {
                        qms_bookingstatus: 1
                    }
                );
            }

            await Xrm.Navigation.openAlertDialog({
                text: "Check-in confirmed successfully."
            });

            window.close();

        }
        catch (e) {

            Xrm.Navigation.openErrorDialog({
                message: e.message
            });
        }
    }
};

window.onload = function () {
    QMSBookingPicker.init();
};