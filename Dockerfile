FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY NuGet.Config ./
COPY src ./src
RUN dotnet publish src/KitchenFlow.KitchenWorker -c Release -o /out/worker
RUN dotnet publish src/Order.Api -c Release -o /out/api
RUN dotnet publish src/KitchenFlow.NotificationApi -c Release -o /out/notifications
RUN dotnet publish src/KitchenFlow.RealtimeClient -c Release -o /out/client

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS client
WORKDIR /app
COPY --from=build /out/client .
USER app
ENTRYPOINT ["dotnet", "KitchenFlow.RealtimeClient.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS notifications
WORKDIR /app
COPY --from=build /out/notifications .
USER app
ENTRYPOINT ["dotnet", "KitchenFlow.NotificationApi.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /out/api .
USER app
ENTRYPOINT ["dotnet", "Order.Api.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS worker
WORKDIR /app
COPY --from=build /out/worker .
USER app
ENTRYPOINT ["dotnet", "KitchenFlow.KitchenWorker.dll"]
