FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Packages.props", "."]
COPY ["TianShiTools.Database.Cloudflare.Api/TianShiTools.Database.Cloudflare.Api.csproj", "TianShiTools.Database.Cloudflare.Api/"]
COPY ["TianShiTools.Database.Common/TianShiTools.Database.Common.csproj", "TianShiTools.Database.Common/"]
COPY ["TianShiTools.AssetBundle/TianShiTools.AssetBundle.csproj", "TianShiTools.AssetBundle/"]
COPY ["BydTools.VFS/BydTools.VFS.csproj", "BydTools.VFS/"]
COPY ["WwiseParserLib/WwiseParserLib.csproj", "WwiseParserLib/"]
RUN dotnet restore "TianShiTools.Database.Cloudflare.Api/TianShiTools.Database.Cloudflare.Api.csproj"

COPY ["TianShiTools.Database.Cloudflare.Api/", "TianShiTools.Database.Cloudflare.Api/"]
COPY ["TianShiTools.Database.Common/", "TianShiTools.Database.Common/"]
COPY ["TianShiTools.AssetBundle/", "TianShiTools.AssetBundle/"]
COPY ["BydTools.VFS/", "BydTools.VFS/"]
COPY ["WwiseParserLib/", "WwiseParserLib/"]

# Enable ReadyToRun for faster Scale-to-Zero cold starts inside Cloudflare Containers
RUN dotnet publish "TianShiTools.Database.Cloudflare.Api/TianShiTools.Database.Cloudflare.Api.csproj" \
    -c Release \
    -r linux-x64 \
    --self-contained false \
    -p:PublishReadyToRun=true \
    -p:UseAppHost=false \
    -o /app/publish

FROM registry.cn-hangzhou.aliyuncs.com/zero-tools/tianshi-tool-api-runtime:latest
WORKDIR /app
COPY --from=build /app/publish .

EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080
# Low-memory GC tuning without hard heap crash ceiling (Endfield manifest.hgmmap + Bundle.blc needs > 640 MiB peak)
ENV DOTNET_gcServer=0
ENV DOTNET_GCConserveMemory=9

ENTRYPOINT ["dotnet", "TianShiTools.Database.Cloudflare.Api.dll"]
