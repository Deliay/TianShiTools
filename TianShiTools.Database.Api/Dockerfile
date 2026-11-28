FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore "TianShiTools.Database.Api/TianShiTools.Database.Api.csproj"
RUN dotnet publish "TianShiTools.Database.Api/TianShiTools.Database.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM registry.cn-hangzhou.aliyuncs.com/zero-tools/tianshi-tool-api-runtime:latest
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080
ENTRYPOINT ["dotnet", "TianShiTools.Database.Api.dll"]
