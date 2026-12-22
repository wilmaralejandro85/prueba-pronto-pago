# Prueba Técnica Finactiva — Pronto Pago

Aplicación full stack de Pronto Pago construida con **.NET (Web API + Worker)**, **SQL Server** y **Angular (standalone components)**.

## Arquitectura y flujo principal

1. **Autenticación demo por rol (`POST /api/auth/demo-login`):** emite un JWT con rol SUPPLIER o OPERATOR.
2. **Proveedor (`SUPPLIER`):**
   - Consulta sus facturas (`GET /api/invoices`).
   - Cotiza facturas elegibles (`POST /api/negotiations/quotes`), calculando descuento, comisión y valor neto.
   - Confirma la negociación de forma atómica con idempotencia (`POST /api/negotiations/{id}/confirm` usando cabecera `Idempotency-Key`), reservando el cupo del pagador.
   - Visualiza el estado de sus negociaciones (`GET /api/negotiations`), incluyendo la referencia de pago cuando el worker finaliza el desembolso (`DISBURSED`).
3. **Worker asíncrono + Tesorería simulada:** procesa las negociaciones confirmadas y actualiza su estado (`DISBURSED` o `DISBURSEMENT_FAILED`).
4. **Operador (`OPERATOR`):**
   - Consulta las negociaciones fallidas (`GET /api/operator/negotiations?status=DISBURSEMENT_FAILED`).
   - Permite **reintentar** el desembolso (`POST /api/operator/negotiations/{id}/retry`) o **cerrar** la negociación liberando el cupo reservado (`POST /api/operator/negotiations/{id}/close`).

## Usuarios demo

| Perfil | Correo | Rol |
| :--- | :--- | :--- |
| Proveedor (S-001) | `proveedor1@demo.test` | `SUPPLIER` |
| Operador | `operador@demo.test` | `OPERATOR` |

## Requisitos previos

- .NET SDK (según la versión configurada en `backend/ProntoPago.sln`)
- Node.js y npm
- SQL Server (probado con SQL Server / SSMS 2019)

## Cómo ejecutar el proyecto localmente

### 1. Base de datos
Ejecuta los scripts de esquema y seed en tu instancia local de SQL Server (asegúrate de tener los registros iniciales de pagadores, facturas y usuarios demo).

### 2. Backend (.NET API)
```powershell
cd backend
dotnet run --project ProntoPago.Api --launch-profile http