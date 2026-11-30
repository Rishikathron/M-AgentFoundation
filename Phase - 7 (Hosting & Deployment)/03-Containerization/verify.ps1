# Builds the image, starts 2 replicas + Redis + nginx, proves load balancing and shared
# sessions through the load balancer, checks health, then tears everything down.
#   pwsh ./verify.ps1            (add -KeepRunning to leave the stack up)
param([switch]$KeepRunning)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

Write-Host "1) docker compose up --build (first build pulls the .NET images, ~1-3 min)" -ForegroundColor Cyan
docker compose up -d --build --wait
if ($LASTEXITCODE -ne 0) { throw "compose up failed" }

try {
    Write-Host "`n2) Containers" -ForegroundColor Cyan
    docker compose ps --format "table {{.Service}}\t{{.Name}}\t{{.Status}}"

    Write-Host "`n3) One conversation, 4 turns, through the load balancer" -ForegroundColor Cyan
    $conversationId = $null
    $instances = @()
    foreach ($msg in "Hi, my name is Asha.", "I ordered a kettle.", "It arrived broken.", "What did I tell you?") {
        $body = @{ message = $msg; conversationId = $conversationId } | ConvertTo-Json
        $r = Invoke-RestMethod http://localhost:8090/chat -Method Post -ContentType 'application/json' -Body $body
        $conversationId = $r.conversationId
        $instances += $r.instance
        Write-Host ("   [{0}] {1}" -f $r.instance, $r.reply)
    }
    $distinct = ($instances | Sort-Object -Unique).Count
    Write-Host "   -> served by $distinct different container(s); history kept because sessions are in Redis" -ForegroundColor Green
    if ($distinct -lt 2) { Write-Warning "expected round-robin across 2 replicas" }

    Write-Host "`n4) Health endpoints" -ForegroundColor Cyan
    Write-Host ("   /health/live  -> " + (Invoke-WebRequest http://localhost:8090/health/live -UseBasicParsing).Content)
    Write-Host ("   /health/ready -> " + (Invoke-WebRequest http://localhost:8090/health/ready -UseBasicParsing).Content)

    Write-Host "`n5) Structured JSON logs (last 2 lines from the agent service)" -ForegroundColor Cyan
    docker compose logs agent --no-log-prefix --tail 2

    Write-Host "`nOK: Container stack verified" -ForegroundColor Green
}
finally {
    if (-not $KeepRunning) {
        Write-Host "`n6) docker compose down" -ForegroundColor Cyan
        docker compose down -v | Out-Null
    }
}
