-- Run against an existing P2PApprovalDB to enable email thread replies.
USE P2PApprovalDB;

ALTER TABLE PurchaseRequests
    ADD COLUMN Remarks VARCHAR(500) NULL AFTER ActionByEmail;

ALTER TABLE PurchaseRequests
    ADD COLUMN ApprovalEmailMessageId VARCHAR(255) NULL AFTER Remarks;

ALTER TABLE PurchaseRequests
    ADD COLUMN ApprovalEmailSubject VARCHAR(500) NULL AFTER ApprovalEmailMessageId;
