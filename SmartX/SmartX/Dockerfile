FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY SmartX/SmartX/SmartX.csproj SmartX/SmartX/
RUN dotnet restore SmartX/SmartX/SmartX.csproj -p:SeparateFrontend=true

COPY SmartX/SmartX/ SmartX/SmartX/
RUN dotnet publish SmartX/SmartX/SmartX.csproj -c Release -o /out --no-restore -p:SeparateFrontend=true

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/App_Data /app/.data-protection \
    && chown -R app:app /app/App_Data /app/.data-protection
COPY --from=build --chown=app:app /out/ ./
USER app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "SmartX.dll"]
