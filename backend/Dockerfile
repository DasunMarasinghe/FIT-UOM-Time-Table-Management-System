# Timetable API image. Build from the backend folder:
#   docker build -t timetable-api backend
# The API listens on port 8080 inside the container.

# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, from the project files only, so Docker can reuse this layer
# when only source code changes.
COPY Timetable.Api/Timetable.Api.csproj Timetable.Api/
COPY src/Timetable.Application/Timetable.Application.csproj src/Timetable.Application/
COPY src/Timetable.Domain/Timetable.Domain.csproj src/Timetable.Domain/
RUN dotnet restore Timetable.Api/Timetable.Api.csproj

COPY Timetable.Api/ Timetable.Api/
COPY src/ src/
RUN dotnet publish Timetable.Api/Timetable.Api.csproj \
    --configuration Release --no-restore --output /app

# ---------- run ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

# Run as the image's built-in non-root user.
USER $APP_UID
ENTRYPOINT ["dotnet", "Timetable.Api.dll"]
