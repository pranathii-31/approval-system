-- =========================================================
-- Procure-to-Pay (P2P) Email Approval System - MySQL Schema
-- =========================================================

CREATE DATABASE IF NOT EXISTS P2PApprovalDB;
USE P2PApprovalDB;

-- Main purchase request table
CREATE TABLE IF NOT EXISTS PurchaseRequests (
    RequestId           VARCHAR(36)     NOT NULL PRIMARY KEY,      -- GUID
    VendorName           VARCHAR(200)    NOT NULL,
    InvoiceNumber         VARCHAR(100)    NOT NULL,
    PurchaseOrderNumber   VARCHAR(100)    NOT NULL,
    Amount                DECIMAL(18,2)   NOT NULL,
    Currency              VARCHAR(10)     NOT NULL,
    Department            VARCHAR(150)    NOT NULL,
    RequesterName         VARCHAR(150)    NOT NULL,
    RequesterEmail        VARCHAR(255)    NOT NULL,
    ApproverEmail          VARCHAR(255)    NOT NULL,               -- designated approver (must match Azure AD login)
    RequestDate            DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    Status                 ENUM('Pending','Approved','Rejected')  NOT NULL DEFAULT 'Pending',
    ActionDate              DATETIME        NULL,
    ActionByEmail           VARCHAR(255)    NULL,
    Remarks                 VARCHAR(500)    NULL,
    ApprovalEmailMessageId  VARCHAR(255)    NULL,
    ApprovalEmailSubject    VARCHAR(500)    NULL,
    CreatedAt                DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt                 DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    INDEX idx_status (Status),
    INDEX idx_approver (ApproverEmail)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Approval / rejection audit history (append-only)
CREATE TABLE IF NOT EXISTS ApprovalHistory (
    HistoryId       BIGINT          NOT NULL AUTO_INCREMENT PRIMARY KEY,
    RequestId       VARCHAR(36)     NOT NULL,
    Action          ENUM('Approved','Rejected','LinkClicked','InvalidAttempt') NOT NULL,
    ActionByEmail   VARCHAR(255)    NULL,
    ActionByName    VARCHAR(150)    NULL,
    IpAddress       VARCHAR(64)     NULL,
    Remarks         VARCHAR(500)    NULL,
    ActionDate      DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_history_request FOREIGN KEY (RequestId)
        REFERENCES PurchaseRequests(RequestId) ON DELETE CASCADE,
    INDEX idx_request (RequestId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Sample dummy record for testing
INSERT INTO PurchaseRequests
    (RequestId, VendorName, InvoiceNumber, PurchaseOrderNumber, Amount, Currency,
     Department, RequesterName, RequesterEmail, ApproverEmail, RequestDate, Status)
VALUES
    (UUID(), 'Acme Supplies Pvt Ltd', 'INV-2026-0456', 'PO-88213', 125000.00, 'INR',
     'IT Infrastructure', 'Rahul Mehta', 'rahul.mehta@company.com',
     'approver@company.com', NOW(), 'Pending');
