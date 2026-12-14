-- Incremental, idempotent RBAC permission sync for existing MySQL workspaces.
-- Date: 2026-12-12
-- Preserves existing users, monasteries, donations, and test data.
-- Ensures Admin and Monk hold documented Donation.Delete / Donation.Create permissions
-- and Space Roles (Owner, Admin, Editor) hold Space_Permission Donation.Delete.

USE hsumchaint_db;

START TRANSACTION;

-- 1. Ensure Donation.Delete exists in system Permission table
INSERT INTO `Permission` (`name`, `is_deleted`)
VALUES ('Donation.Delete', 0)
ON DUPLICATE KEY UPDATE `is_deleted` = 0;

-- 2. Map Donation.Delete to Admin (Role 1) and Monk (Role 2)
INSERT INTO `Role_Permission` (`role_id`, `permission_id`, `is_deleted`)
SELECT r.`id`, p.`id`, 0
FROM `Role` r
CROSS JOIN `Permission` p
WHERE r.`name` IN ('Admin', 'Monk') AND r.`is_deleted` = 0
  AND p.`name` = 'Donation.Delete' AND p.`is_deleted` = 0
ON DUPLICATE KEY UPDATE `is_deleted` = 0;

-- 3. Ensure Monk (Role 2) holds Donation.Create for manual/batch/recurring monastery donations
INSERT INTO `Role_Permission` (`role_id`, `permission_id`, `is_deleted`)
SELECT r.`id`, p.`id`, 0
FROM `Role` r
CROSS JOIN `Permission` p
WHERE r.`name` = 'Monk' AND r.`is_deleted` = 0
  AND p.`name` = 'Donation.Create' AND p.`is_deleted` = 0
ON DUPLICATE KEY UPDATE `is_deleted` = 0;

-- 4. Ensure Space_Permission includes Donation.Delete
INSERT INTO `Space_Permission` (`name`, `description`, `is_deleted`)
VALUES ('Donation.Delete', 'Permanently delete unfulfilled or accidental donation records', 0)
ON DUPLICATE KEY UPDATE `description` = VALUES(`description`), `is_deleted` = 0;

-- 5. Map Space_Permission Donation.Delete to Owner, Admin, and Editor space roles
INSERT INTO `Space_Role_Permission` (`space_role_id`, `space_permission_id`, `is_deleted`)
SELECT sr.`id`, sp.`id`, 0
FROM `Space_Role` sr
CROSS JOIN `Space_Permission` sp
WHERE sr.`name` IN ('Owner', 'Admin', 'Editor') AND sr.`is_deleted` = 0
  AND sp.`name` = 'Donation.Delete' AND sp.`is_deleted` = 0
ON DUPLICATE KEY UPDATE `is_deleted` = 0;

COMMIT;
