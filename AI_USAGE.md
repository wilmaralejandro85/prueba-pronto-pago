# Uso de IA - Prueba Técnica Pronto Pago

## Registro de interacciones

### 1. Validación E2E de backend (cotización, confirmación atómica e idempotencia)
- **Herramienta:** Gemini
- **Objetivo y contexto:** Comprobar que el flujo completo del backend (.NET + SQL Server) funcionara correctamente para cotización, confirmación con idempotencia y desembolso asíncrono antes de construir el frontend.
- **Prompt:** Se compartieron los resultados de la ejecución en PowerShell del flujo `demo-login` -> `POST /api/negotiations/quotes` (`INV-002`) -> doble `POST /api/negotiations/{id}/confirm` con la misma `Idempotency-Key` -> `GET /api/negotiations`.
- **Resultado:** La IA ayudó a contrastar los cálculos financieros devueltos (`totalFaceAmount = 2500.50`, `totalDiscount = 18.75`, `totalCommission = 12.50`, `totalNetAmount = 2469.25`), confirmar el replay idempotente (`200` / `200`) y sugerir el checklist previo al frontend (CORS en `Program.cs`, commit y pruebas).
- **Mi decisión:** Con el backend validado de punta a punta, prioricé iniciar el desarrollo del frontend en Angular conectado a `http://localhost:5069` para completar la demo funcional.
- **Cómo lo verifiqué:** Ejecuté el flujo completo en PowerShell y confirmé en la respuesta que la negociación `5614a8e1-c2c7-4c16-bb7d-1eb886b4254c` quedó en `DISBURSED` con referencia de pago generada por el worker.

### 2. Estructura base e integración del frontend en Angular
- **Herramienta:** Gemini
- **Objetivo y contexto:** Acelerar el scaffolding del proyecto Angular standalone ya creado en `frontend/` para consumir los endpoints de autenticación, facturas, negociaciones y operador.
- **Prompt:** Se solicitó armar los servicios base y vistas mínimas conectadas al backend, partiendo de la estructura existente en la carpeta `frontend`.
- **Resultado:** Se generó la base de `auth.service.ts`, `auth.interceptor.ts` (adjunta `Authorization: Bearer` e `Idempotency-Key` en peticiones `POST`), `api.service.ts` y los componentes `login`, `supplier` y `operator`, además de la configuración en `app.config.ts` y `app.routes.ts`.
- **Mi decisión:** Implementé los componentes standalone sin librerías pesadas para mantener el proyecto limpio, fácil de levantar y fiel a los contratos del backend.
- **Cómo lo verifiqué:** Ejecuté `npm start` dentro de `frontend/`, confirmé compilación limpia sin errores en `http://localhost:4200/` y validé el acceso a las pantallas.

### 3. Diagnóstico de error `403 Forbidden` y protección de rutas por rol (`roleGuard`)
- **Herramienta:** Gemini
- **Objetivo y contexto:** Al ingresar como Operador (`operador@demo.test`), la aplicación mostraba `/supplier` con `undefined` y un error `403 (Forbidden)` en `GET /api/invoices` y `GET /api/negotiations`.
- **Prompt:** Se compartieron capturas del navegador y la consola de DevTools mostrando el error `403`, y se pidió cómo implementar `role.guard.ts`, `app.routes.ts` y el ajuste en `auth.service.ts` y `login.component.ts`.
- **Resultado:** Se identificó que faltaba protección de rutas por rol y que el login podía dejar `role`/`email` vacíos o en `undefined`. Se propuso crear `roleGuard`, limpiar `localStorage` y actualizar `AuthService.demoLogin` para extraer el rol y correo de forma segura (incluyendo decodificación del payload JWT como respaldo) y redirigir con `this.auth.getRole()`.
- **Mi decisión:** Corregí un `];` duplicado en `app.routes.ts`, apliqué `roleGuard` a `/supplier` y `/operator`, ajusté `auth.service.ts` y `login.component.ts`, y reinicié el servidor de desarrollo para probar con sesión limpia.
- **Cómo lo verifiqué:** Al reiniciar y abrir `/login` en limpio, **Operador** redirigió correctamente a `http://localhost:4200/operator` mostrando `operador@demo.test` sin errores `403`, y **Proveedor** cargó `/supplier` con sus facturas y negociaciones.

### 4. Pruebas funcionales del panel de Operador (`Reintentar` y `Cerrar`)
- **Herramienta:** Gemini
- **Objetivo y contexto:** Validar que el panel de Operador no solo cargara vacío correctamente, sino que ejecutara bien las acciones de reintento y cierre sobre negociaciones fallidas.
- **Prompt:** Se pidió un plan de pruebas para verificar si el módulo de Operador estaba funcionando correctamente.
- **Resultado:** Se definió una prueba controlada pasando una negociación a `DISBURSEMENT_FAILED` en SQL Server (SSMS 2019) para ejercitar los botones **Reintentar** y **Cerrar** desde la UI.
- **Mi decisión:** Ejecuté las pruebas manualmente sobre la base de datos y la interfaz para confirmar el impacto tanto en la bandeja de Operador como en la vista de Proveedor.
- **Cómo lo verifiqué:** Confirmé que al pulsar **Reintentar** o **Cerrar**, la negociación desaparece de la bandeja de `DISBURSEMENT_FAILED` con su respectivo mensaje y el cambio de estado se refleja también en el panel de Proveedor.

### 5. Documentación de entrega (`README.md` y registro de IA)
- **Herramienta:** Gemini
- **Objetivo y contexto:** Dejar documentados los pasos de ejecución local, usuarios demo y un registro transparente del uso de IA.
- **Prompt:** Se solicitó ayuda para redactar el `README.md` y estructurar el archivo de uso de IA de forma honesta.
- **Resultado:** Se obtuvo la plantilla base del `README.md` con comandos de ejecución, endpoints principales y estructura de documentación de IA.
- **Mi decisión:** Revisé y ajusté el contenido para que refleje exactamente mi arquitectura, las pruebas ejecutadas y mi criterio en cada decisión técnica.
- **Cómo lo verifiqué:** Contrasté cada comando, ruta, correo demo y comportamiento documentado contra lo probado localmente en PowerShell, SSMS y el navegador.