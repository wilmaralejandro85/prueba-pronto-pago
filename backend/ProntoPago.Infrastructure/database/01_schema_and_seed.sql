IF DB_ID(N'ProntoPago') IS NULL
    CREATE DATABASE ProntoPago;
GO

USE ProntoPago;
GO

IF OBJECT_ID(N'dbo.payers', N'U') IS NULL
CREATE TABLE dbo.payers (
    id NVARCHAR(20) NOT NULL PRIMARY KEY,
    name NVARCHAR(120) NOT NULL,
    credit_limit DECIMAL(18,2) NOT NULL,
    reserved_amount DECIMAL(18,2) NOT NULL DEFAULT 0.00,
    used_amount DECIMAL(18,2) NOT NULL DEFAULT 0.00,
    CONSTRAINT CK_payers_credit_non_negative CHECK (credit_limit - reserved_amount - used_amount >= 0)
);

IF OBJECT_ID(N'dbo.users', N'U') IS NULL
CREATE TABLE dbo.users (
    id NVARCHAR(30) NOT NULL PRIMARY KEY,
    supplier_id NVARCHAR(20) NULL,
    name NVARCHAR(120) NOT NULL,
    email NVARCHAR(120) NOT NULL UNIQUE,
    role NVARCHAR(20) NOT NULL
);

IF OBJECT_ID(N'dbo.invoices', N'U') IS NULL
CREATE TABLE dbo.invoices (
    id NVARCHAR(20) NOT NULL PRIMARY KEY,
    supplier_id NVARCHAR(20) NOT NULL,
    payer_id NVARCHAR(20) NOT NULL REFERENCES dbo.payers(id),
    amount DECIMAL(18,2) NOT NULL,
    due_date DATE NOT NULL,
    status NVARCHAR(20) NOT NULL,
    active_negotiation_id UNIQUEIDENTIFIER NULL
);

IF OBJECT_ID(N'dbo.negotiations', N'U') IS NULL
CREATE TABLE dbo.negotiations (
    id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    supplier_id NVARCHAR(20) NOT NULL,
    payer_id NVARCHAR(20) NOT NULL REFERENCES dbo.payers(id),
    status NVARCHAR(30) NOT NULL,
    value_date DATE NOT NULL,
    quoted_expires_at DATETIMEOFFSET NOT NULL,
    total_face_amount DECIMAL(18,2) NOT NULL,
    total_discount DECIMAL(18,2) NOT NULL,
    total_commission DECIMAL(18,2) NOT NULL,
    total_net_amount DECIMAL(18,2) NOT NULL,
    payment_reference NVARCHAR(64) NULL UNIQUE,
    created_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    updated_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET()
);

IF OBJECT_ID(N'dbo.negotiation_items', N'U') IS NULL
CREATE TABLE dbo.negotiation_items (
    negotiation_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.negotiations(id),
    invoice_id NVARCHAR(20) NOT NULL REFERENCES dbo.invoices(id),
    face_amount DECIMAL(18,2) NOT NULL,
    term_days INT NOT NULL,
    annual_rate DECIMAL(9,4) NOT NULL,
    discount DECIMAL(18,2) NOT NULL,
    commission DECIMAL(18,2) NOT NULL,
    net_amount DECIMAL(18,2) NOT NULL,
    CONSTRAINT PK_negotiation_items PRIMARY KEY (negotiation_id, invoice_id)
);

IF OBJECT_ID(N'dbo.audit_events', N'U') IS NULL
CREATE TABLE dbo.audit_events (
    id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    entity_type NVARCHAR(30) NOT NULL,
    entity_id NVARCHAR(64) NOT NULL,
    from_state NVARCHAR(30) NULL,
    to_state NVARCHAR(30) NOT NULL,
    credit_delta_reserved DECIMAL(18,2) NOT NULL DEFAULT 0.00,
    credit_delta_used DECIMAL(18,2) NOT NULL DEFAULT 0.00,
    actor_role NVARCHAR(20) NOT NULL,
    actor_id NVARCHAR(64) NOT NULL,
    correlation_id NVARCHAR(64) NOT NULL,
    created_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET()
);

IF OBJECT_ID(N'dbo.idempotency_keys', N'U') IS NULL
CREATE TABLE dbo.idempotency_keys (
    idempotency_key NVARCHAR(128) NOT NULL,
    endpoint NVARCHAR(120) NOT NULL,
    actor_id NVARCHAR(64) NOT NULL,
    request_hash CHAR(64) NOT NULL,
    status NVARCHAR(20) NOT NULL,
    response_code INT NULL,
    response_body NVARCHAR(MAX) NULL,
    created_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
    expires_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT PK_idempotency_keys PRIMARY KEY (idempotency_key, endpoint, actor_id)
);

IF OBJECT_ID(N'dbo.treasury_payments', N'U') IS NULL
CREATE TABLE dbo.treasury_payments (
    payment_reference NVARCHAR(64) NOT NULL PRIMARY KEY,
    negotiation_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.negotiations(id),
    mode_used NVARCHAR(30) NOT NULL,
    attempts INT NOT NULL DEFAULT 0,
    status NVARCHAR(30) NOT NULL,
    executed_at DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET()
);
GO

-- Seed Anexo A (idempotente)
IF NOT EXISTS (SELECT 1 FROM dbo.payers WHERE id = N'P-001')
    INSERT INTO dbo.payers (id, name, credit_limit, reserved_amount, used_amount)
    VALUES (N'P-001', N'Corporación Ancla Demo S.A.', 50000.00, 0.00, 0.00);

MERGE dbo.users AS target
USING (VALUES
    (N'USR-S001', N'S-001', N'Proveedor Andino Demo S.A.', N'proveedor1@demo.test', N'SUPPLIER'),
    (N'USR-S002', N'S-002', N'Distribuciones Litoral Demo Cía. Ltda.', N'proveedor2@demo.test', N'SUPPLIER'),
    (N'USR-OP1',  NULL,      N'Operador del banco', N'operador@demo.test', N'OPERATOR')
) AS src (id, supplier_id, name, email, role)
ON target.id = src.id
WHEN NOT MATCHED THEN
    INSERT (id, supplier_id, name, email, role)
    VALUES (src.id, src.supplier_id, src.name, src.email, src.role);

MERGE dbo.invoices AS target
USING (VALUES
    (N'INV-001', N'S-001', N'P-001', 10000.00, '2026-04-16', N'AVAILABLE'),
    (N'INV-002', N'S-001', N'P-001',  2500.50, '2026-04-01', N'AVAILABLE'),
    (N'INV-003', N'S-001', N'P-001',  1006.00, '2026-04-01', N'AVAILABLE'),
    (N'INV-004', N'S-001', N'P-001',   200.00, '2026-03-12', N'AVAILABLE'),
    (N'INV-005', N'S-001', N'P-001',  8000.00, '2026-03-06', N'AVAILABLE'),
    (N'INV-006', N'S-001', N'P-001',  5000.00, '2026-09-30', N'AVAILABLE'),
    (N'INV-007', N'S-001', N'P-001',  3000.00, '2026-05-15', N'NEGOTIATED'),
    (N'INV-008', N'S-001', N'P-001',  4200.00, '2026-05-29', N'AVAILABLE'),
    (N'INV-009', N'S-001', N'P-001', 12000.00, '2026-06-10', N'AVAILABLE'),
    (N'INV-010', N'S-002', N'P-001',  7500.00, '2026-04-20', N'AVAILABLE'),
    (N'INV-011', N'S-002', N'P-001', 30000.00, '2026-04-15', N'AVAILABLE'),
    (N'INV-012', N'S-001', N'P-001', 30000.00, '2026-04-15', N'AVAILABLE'),
    (N'INV-013', N'S-001', N'P-001',  1500.00, '2026-04-10', N'BLOCKED')
) AS src (id, supplier_id, payer_id, amount, due_date, status)
ON target.id = src.id
WHEN NOT MATCHED THEN
    INSERT (id, supplier_id, payer_id, amount, due_date, status)
    VALUES (src.id, src.supplier_id, src.payer_id, src.amount, src.due_date, src.status);
GO