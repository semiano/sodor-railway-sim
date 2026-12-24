FROM mcr.microsoft.com/dotnet/sdk:8.0.428 AS build
WORKDIR /source
COPY src/SodorSim.Core/*.csproj src/SodorSim.Core/
COPY src/SodorSim.Episodes/*.csproj src/SodorSim.Episodes/
COPY src/SodorSim.Server/*.csproj src/SodorSim.Server/
RUN dotnet restore src/SodorSim.Server
COPY src/ src/
RUN dotnet publish src/SodorSim.Server -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/aspnet:8.0.34
WORKDIR /app
COPY --from=build /out .
COPY data/ data/
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
RUN mkdir /ledger && chown app:app /ledger
USER app
HEALTHCHECK --interval=15s --timeout=5s --start-period=5s --retries=3 \
  CMD ["dotnet", "SodorSim.Server.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "SodorSim.Server.dll"]
