FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY SmartX/SmartX.Client/SmartX.Client.csproj SmartX/SmartX.Client/
COPY SmartX/SmartX/Contracts/ SmartX/SmartX/Contracts/
RUN dotnet restore SmartX/SmartX.Client/SmartX.Client.csproj

COPY SmartX/SmartX.Client/ SmartX/SmartX.Client/
RUN dotnet publish SmartX/SmartX.Client/SmartX.Client.csproj -c Release -o /out --no-restore

FROM nginx:alpine
COPY --from=build /out/wwwroot/ /usr/share/nginx/html/
COPY docker/nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
