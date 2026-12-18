# Run from repository root in PowerShell 7. Each run gets an isolated Compose project.
param([switch]$SkipRegression, [switch]$KeepRunning)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$previous = @{}
foreach ($key in @(
    'COMPOSE_PROJECT_NAME'
    'POSTGRES_PASSWORD'
    'RABBITMQ_PASSWORD'
    'RABBITMQ_USER'
    'POSTGRES_PORT'
    'RABBITMQ_PORT'
    'RABBITMQ_MANAGEMENT_PORT'
    'ORDER_API_PORT'
    'NOTIFICATION_API_PORT'
    'KITCHEN_COOKING_SECONDS'
    'PUBLIC_ORDER_API_URL'
    'TRACKING_ORIGIN'
    'ConnectionStrings__Orders'
)) {
    $previous[$key] = [Environment]::GetEnvironmentVariable($key)
}
try {
    $env:COMPOSE_PROJECT_NAME = "kfw4test-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
    $env:POSTGRES_PASSWORD = [guid]::NewGuid().ToString('N')
    $env:RABBITMQ_PASSWORD = [guid]::NewGuid().ToString('N')
    $env:RABBITMQ_USER = 'kitchenflow'
    $env:POSTGRES_PORT = '57432'
    $env:RABBITMQ_PORT = '57672'
    $env:RABBITMQ_MANAGEMENT_PORT = '57673'
    $env:ORDER_API_PORT = '57080'
    $env:NOTIFICATION_API_PORT = '57090'
    $env:KITCHEN_COOKING_SECONDS = '5'
    $env:PUBLIC_ORDER_API_URL = "http://localhost:$env:ORDER_API_PORT"
    $env:TRACKING_ORIGIN = "http://localhost:$env:NOTIFICATION_API_PORT"
    $env:ConnectionStrings__Orders = "Host=localhost;Port=$env:POSTGRES_PORT;Database=kitchenflow;Username=kitchenflow;Password=$env:POSTGRES_PASSWORD"

    dotnet tool restore
    dotnet build -c Release
    dotnet run -c Release --no-build --project tests/KitchenFlow.Notification.Tests
    dotnet run -c Release --no-build --project tests/KitchenFlow.Contracts.Tests
    npm install --prefix .local/week4 --no-audit --no-fund --ignore-scripts playwright-core@1.66.1
    try {
        docker compose up -d --wait postgres rabbitmq
        dotnet ef database update --configuration Release --no-build --project src/Order.Api
        docker compose --profile apps --profile client build
        docker compose --profile apps up -d
        node tests/KitchenFlow.Notification.Tests/realtime.cjs
    } finally {
        if ($KeepRunning) {
            Write-Host "Retained project $env:COMPOSE_PROJECT_NAME"
        } else {
            docker compose --profile apps --profile client down --volumes
        }
    }
    if (!$SkipRegression) {
        $regression = "$env:COMPOSE_PROJECT_NAME-regression"
        try {
            pwsh -NoProfile -File scripts/Test-Week2.ps1 -Project $regression
            Write-Host 'PASS TC27 Week 2 and Week 3 regression'
        } finally {
            docker compose -p $regression --profile apps down --volumes
        }
    }
} finally {
    foreach ($key in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previous[$key])
    }
}
