# Runs the Week 2 regression cases plus the Week 3 integration cases.
param([string]$Project = "kitchenflow-test-$([guid]::NewGuid().ToString('N').Substring(0, 8))")

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$env:POSTGRES_PASSWORD = [guid]::NewGuid().ToString('N')
$env:RABBITMQ_PASSWORD = [guid]::NewGuid().ToString('N')
$env:RABBITMQ_USER = 'kitchenflow'
$env:POSTGRES_PORT = '55432'
$env:RABBITMQ_PORT = '55672'
$env:RABBITMQ_MANAGEMENT_PORT = '55673'
$env:ORDER_API_PORT = '55080'
$env:KITCHEN_COOKING_SECONDS = '4'
$env:ConnectionStrings__Orders = "Host=127.0.0.1;Port=$env:POSTGRES_PORT;Database=kitchenflow;Username=kitchenflow;Password=$env:POSTGRES_PASSWORD"
$api = "http://127.0.0.1:$env:ORDER_API_PORT"
$management = "http://127.0.0.1:$env:RABBITMQ_MANAGEMENT_PORT/api"
$credentials = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("kitchenflow:$env:RABBITMQ_PASSWORD"))
$headers = @{ Authorization = "Basic $credentials" }

function Compose { docker compose -p $Project --profile apps @args }
function Sql($Statement) {
    $Statement | docker compose -p $Project exec -T postgres psql -U kitchenflow -d kitchenflow -v ON_ERROR_STOP=1 -At
}
function Check($Condition, $Message) { if (!$Condition) { throw $Message } }
function Wait-Until([scriptblock]$Condition, [string]$Message, [int]$Seconds = 45) {
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    do {
        if (& $Condition) { return }
        Start-Sleep -Milliseconds 200
    } while ([DateTime]::UtcNow -lt $deadline)
    throw $Message
}
function Get-Status($Order) { (Invoke-RestMethod "$api/orders/$($Order.id)").status }
function Get-Queue($Name) {
    Invoke-RestMethod "$management/queues/%2F/$Name" -Headers $headers
}
function Publish($Payload) {
    $body = @{
        properties = @{ delivery_mode = 2; content_type = 'application/json' }
        routing_key = 'kitchen.orders'
        payload = $Payload
        payload_encoding = 'string'
    } | ConvertTo-Json -Compress
    $result = Invoke-RestMethod "$management/exchanges/%2F/amq.default/publish" -Headers $headers `
        -Method Post -ContentType application/json -Body $body
    Check $result.routed 'RabbitMQ did not route the test message'
}
function New-Order {
    $response = Invoke-WebRequest "$api/orders" -Method Post -ContentType application/json `
        -Body '{"customerId":1,"items":[{"menuItemId":1,"quantity":2}]}'
    $order = $response.Content | ConvertFrom-Json
    Check ($response.StatusCode -eq 201 -and $order.status -eq 'Pending') 'Expected 201 and Pending'
    Check ($response.Headers.Location[0] -eq "/orders/$($order.id)") 'Unexpected Location'
    Write-Host "POST 201 $($response.Headers.Location[0]) $($response.Content)"
    $order
}
function Cancel-Order($Id) {
    (Invoke-WebRequest "$api/orders/$Id/cancel" -Method Post -SkipHttpErrorCheck).StatusCode
}
function Broker-Post($Path, $Body) {
    Invoke-RestMethod "$management/$Path" -Headers $headers -Method Post -ContentType application/json `
        -Body ($Body | ConvertTo-Json -Compress)
}
function Get-Messages($Queue) {
    Broker-Post "queues/%2F/$Queue/get" @{ count = 100; ackmode = 'ack_requeue_false'; encoding = 'auto' }
}
function Wait-Api {
    Wait-Until {
        try { (Invoke-WebRequest "$api/menu" -TimeoutSec 2).StatusCode -eq 200 } catch { $false }
    } 'Order API is unavailable'
}

Push-Location (Join-Path $PSScriptRoot '..')
try {
    docker info --format '{{.ServerVersion}}'
    Compose up -d --wait postgres rabbitmq
    dotnet restore --configfile NuGet.Config
    dotnet tool install dotnet-ef --version 10.0.4 --tool-path ".local/$Project/ef" --configfile NuGet.Config
    & ".local/$Project/ef/dotnet-ef" database update --project src/Order.Api
    Compose up -d --build order-api
    Wait-Api
    $first = New-Order
    $sql = 'SELECT "Status" FROM "Orders" WHERE "Id" = ' + "'$($first.id)'"
    $status = Sql $sql
    Check ($status -eq 'Pending') 'PostgreSQL did not store Pending'
    Wait-Until {
        (Compose logs --no-color order-api | Out-String) -match "RabbitMQ confirmed message .* for order $($first.id)"
    } 'Confirmation missing'
    Write-Host 'PASS TC01–TC03 RabbitMQ connection, PostgreSQL Pending, confirm'

    Compose up -d --build kitchen-worker
    Wait-Until { (Get-Status $first) -eq 'Preparing' } 'Preparing was not observed'
    Wait-Until { (Get-Status $first) -eq 'Ready' } 'Ready was not observed'
    Write-Host 'PASS TC04–TC05 Preparing then Ready'

    $activeOrders = @(1..3 | ForEach-Object { New-Order })
    Wait-Until {
        $statuses = @($activeOrders | ForEach-Object { Get-Status $_ })
        @($statuses | Where-Object { $_ -ne 'Ready' }).Count -eq 0
    } 'Active orders did not finish'
    $workerLogs = Compose logs --no-color kitchen-worker | Out-String
    $lastReady = -1
    foreach ($order in $activeOrders) {
        $start = $workerLogs.IndexOf("Order $($order.id) is Preparing")
        $ready = $workerLogs.IndexOf("Order $($order.id) is Ready")
        Check ($start -gt $lastReady -and $ready -gt $start) 'Worker did not process sequentially'
        $lastReady = $ready
    }
    Write-Host 'PASS TC06 Three orders processed sequentially'

    Compose stop kitchen-worker
    $queued = @(1..3 | ForEach-Object { New-Order })
    Wait-Until { (Get-Queue 'kitchen.orders').messages_ready -eq 3 } 'Expected three queued messages'
    foreach ($order in $queued) { Check ((Get-Status $order) -eq 'Pending') 'Queued order is not Pending' }
    Write-Host 'PASS TC07 Three durable queued orders with Worker stopped'
    Compose start kitchen-worker
    foreach ($order in $queued) { Wait-Until { (Get-Status $order) -eq 'Ready' } 'Queued order not Ready' }
    Write-Host 'PASS TC08 Queued orders reached Ready after Worker restart'

    Publish (@{ messageId = [guid]::NewGuid(); orderId = $first.id; createdAt = [DateTime]::UtcNow } | ConvertTo-Json)
    Wait-Until {
        (Compose logs --no-color kitchen-worker | Out-String) -match "Skipping order $($first.id) in status Ready"
    } 'Duplicate was not skipped'
    Check ((Get-Status $first) -eq 'Ready') 'Duplicate changed the order state'
    Write-Host 'PASS TC09 Ready duplicate skipped'
    Publish '{'
    Wait-Until { (Get-Queue 'kitchen.orders.dead').messages_ready -ge 1 } 'Invalid message did not reach DLQ'
    Check ((Compose logs --no-color kitchen-worker | Out-String) -match 'Invalid kitchen message') 'Invalid message log missing'
    $afterPoison = New-Order
    Wait-Until { (Get-Status $afterPoison) -eq 'Ready' } 'Worker stopped after malformed message'
    Write-Host 'PASS TC10 Invalid message logged and dead-lettered; Worker still running'

    Compose restart order-api
    Wait-Api
    Check ((Get-Status $first) -eq 'Ready') 'Order did not persist after API restart'
    Write-Host 'PASS TC11 Order persisted after API restart'

    Compose stop kitchen-worker
    Compose stop rabbitmq
    $outage = New-Order
    $pending = 'SELECT count(*) FROM "OutboxMessages" WHERE "OrderId" = ' + "'$($outage.id)'" + ' AND "SentAtUtc" IS NULL'
    Check ((Sql $pending) -eq '1') 'Outage order was not queued in PostgreSQL'
    Check ((Get-Status $outage) -eq 'Pending') 'Outage order was not persisted'
    Wait-Until {
        (Compose logs --no-color order-api | Out-String) -match "did not confirm outbox message .* for order $($outage.id)"
    } 'Publish failure log missing'
    Compose restart order-api
    Wait-Api
    $constraint = 'ALTER TABLE "OutboxMessages" ADD CONSTRAINT "reject_test_confirm" CHECK ("OrderId" <> ' +
        "'$($outage.id)'" + ' OR "SentAtUtc" IS NULL) NOT VALID'
    Sql $constraint
    try {
        Compose up -d --wait rabbitmq
        Wait-Until { (Get-Queue 'kitchen.orders').messages_ready -ge 2 } 'Failed marker update did not cause redelivery'
        $messageId = Sql ('SELECT "Id" FROM "OutboxMessages" WHERE "OrderId" = ' + "'$($outage.id)'")
        $acceptances = @(Compose logs --no-color order-api |
            Select-String -SimpleMatch "Broker accepted outbox message $messageId for order $($outage.id)")
        Check ($acceptances.Count -ge 2) 'Publisher did not reuse the outbox message ID'
        Check ((Sql $pending) -eq '1') 'Uncommitted marker was considered sent'
    } finally {
        Sql 'ALTER TABLE "OutboxMessages" DROP CONSTRAINT "reject_test_confirm"'
    }
    Wait-Until { (Sql $pending) -eq '0' } 'Confirmed marker was not saved'
    Compose start kitchen-worker
    Wait-Until { (Get-Status $outage) -eq 'Ready' } 'Outbox did not dispatch outage order after restart'
    Write-Host 'PASS TC12 Outbox recovered after API and RabbitMQ restarts'
    Write-Host 'PASS W3 Confirmed publish with failed marker is retried with the same message ID'

    Compose stop kitchen-worker
    $scratch = New-Item -ItemType Directory -Path ".local/$Project/regression/docs" -Force
    Push-Location $scratch.Parent.FullName
    try {
        & (Join-Path $PSScriptRoot 'Test-OrderApi.ps1') -BaseUrl $api
    } finally { Pop-Location }
    Write-Host 'PASS TC13 Week 1 HTTP regression suite'

    $body = '{"customerId":1,"items":[{"menuItemId":1,"quantity":1}]}'
    $rollbackOrder = New-Order
    $before = Sql 'SELECT (SELECT count(*) FROM "Orders"), (SELECT count(*) FROM "OrderItem"), (SELECT count(*) FROM "OutboxMessages")'
    Sql @'
ALTER TABLE "OutboxMessages" ADD CONSTRAINT "reject_test_insert" CHECK (false) NOT VALID
'@
    try {
        $failed = Invoke-WebRequest "$api/orders" -Method Post -ContentType application/json -Body $body -SkipHttpErrorCheck
        Check ($failed.StatusCode -eq 500) 'Expected outbox write failure'
        $after = Sql 'SELECT (SELECT count(*) FROM "Orders"), (SELECT count(*) FROM "OrderItem"), (SELECT count(*) FROM "OutboxMessages")'
        Check ($after -eq $before) 'Order, item or outbox row survived rollback'
        Check ((Cancel-Order $rollbackOrder.id) -eq 500 -and (Get-Status $rollbackOrder) -eq 'Pending') 'Status survived failed outbox insert'
    } finally {
        Sql 'ALTER TABLE "OutboxMessages" DROP CONSTRAINT "reject_test_insert"'
    }
    Write-Host 'PASS W3 Atomic rollback on outbox insert failure'

    $null = Invoke-RestMethod "$management/queues/%2F/week3.audit-test" -Headers $headers -Method Put `
        -ContentType application/json -Body '{"durable":true}'
    $null = Broker-Post 'bindings/%2F/e/kitchen.events/q/week3.audit-test' @{ routing_key = 'order.status.changed.v1' }
    $cancelled = New-Order
    Check ((Cancel-Order $cancelled.id) -eq 204 -and (Cancel-Order $cancelled.id) -eq 204) 'Cancellation failed'
    Check ((Cancel-Order ([guid]::NewGuid())) -eq 404) 'Missing order did not return 404'
    Check ((Get-Status $cancelled) -eq 'Cancelled') 'Cancelled state was not persisted'
    $cancelSql = 'SELECT count(*) FROM "OutboxMessages" WHERE "OrderId" = ' + "'$($cancelled.id)'" + ' AND "Type" = ''OrderStatusChangedV1'''
    Check ((Sql $cancelSql) -eq '1') 'Repeated cancellation produced an extra event'
    $sentSql = $cancelSql + ' AND "SentAtUtc" IS NOT NULL'
    Wait-Until { (Sql $sentSql) -eq '1' } 'Cancellation event was not confirmed'
    $events = foreach ($name in @('kitchen.notifications.order-status', 'week3.audit-test')) {
        Get-Messages $name | ForEach-Object { $_.payload | ConvertFrom-Json } |
            Where-Object { $_.orderId -eq $cancelled.id }
    }
    Check (@($events).Count -eq 2 -and $events[0].eventId -eq $events[1].eventId -and
        $events[0].status -eq 'Cancelled' -and $events[0].version -eq 1) 'Pub/sub did not deliver the same event'
    Compose start kitchen-worker
    Wait-Until {
        (Compose logs --no-color kitchen-worker | Out-String) -match "Skipping order $($cancelled.id) in status Cancelled"
    } 'Worker processed a cancelled order'
    Write-Host 'PASS W3 Cancellation wins, repeated call is idempotent, two queues receive the same event'

    $preparing = New-Order
    Wait-Until { (Get-Status $preparing) -eq 'Preparing' } 'Preparing was not observed'
    Check ((Cancel-Order $preparing.id) -eq 409) 'Worker claim should win'
    Wait-Until { (Get-Status $preparing) -eq 'Ready' } 'Order did not reach Ready'
    Check ((Cancel-Order $preparing.id) -eq 409) 'Ready order should reject cancellation'
    $statusSql = 'SELECT count(*) FROM "OutboxMessages" WHERE "OrderId" = ' + "'$($preparing.id)'" + ' AND "Type" = ''OrderStatusChangedV1'''
    Check ((Sql $statusSql) -eq '2') 'Expected Preparing and Ready events'
    $jobSql = 'SELECT "Payload" FROM "OutboxMessages" WHERE "OrderId" = ' + "'$($preparing.id)'" + ' AND "Type" = ''OrderCreatedMessage'''
    Publish (Sql $jobSql)
    Wait-Until {
        (Compose logs --no-color kitchen-worker | Out-String) -match "Skipping order $($preparing.id) in status Ready"
    } 'Replayed work was not skipped'
    Check ((Sql $statusSql) -eq '2') 'Replayed work produced another status event'
    Write-Host 'PASS W3 Worker claim wins, Ready cannot be cancelled, replay emits no duplicate event'
} finally {
    Pop-Location
    Write-Host "Compose project retained for inspection: $Project"
}
