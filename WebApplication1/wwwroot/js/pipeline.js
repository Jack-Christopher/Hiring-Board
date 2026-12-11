(function () {
    var board = document.querySelector(".board");
    if (!board || !window.signalR) return;
    var jobId = Number(board.getAttribute("data-job"));
    var connection = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/pipeline")
        .withAutomaticReconnect()
        .build();

    connection.on("statusChanged", function (message) {
        var card = board.querySelector("[data-application='" + message.applicationId + "']");
        var column = board.querySelector("[data-status='" + message.status + "'] .column-cards");
        if (card && column) column.appendChild(card);
    });

    connection.start().then(function () {
        return connection.invoke("Watch", jobId);
    }).catch(function () {
        // El tablero sigue siendo el POST. El socket es el aviso a las otras pantallas.
    });
})();
