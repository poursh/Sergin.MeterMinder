using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <summary>
/// A fingerprint of each object list, kept by Postgres: <c>dc.object_list_fingerprint</c> is the rule, and triggers keep
/// <c>objects_fingerprint</c> on <c>dc.firmware_object_list</c> and <c>dc.device_object_list_read</c> equal to it over the
/// owner's rows after every write, whoever writes. The columns are not in the EF model. A change to the rule is a new
/// migration that replaces the function and refills both columns.
/// </summary>
public partial class AddObjectListFingerprints : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The rule: an object is its class id, OBIS code and version (never its access modes). The empty set has a value too.
        // The per-owner functions are VOLATILE on purpose: each call reads with a fresh snapshot, so a write that waited on an
        // owner row's lock hashes the rows the other transaction committed meanwhile, not the snapshot it started with.
        migrationBuilder.Sql(
            """
            CREATE FUNCTION dc.object_list_fingerprint(class_ids integer[], obises text[], versions integer[]) RETURNS uuid
            LANGUAGE sql IMMUTABLE AS $$
                SELECT md5(coalesce(string_agg(t.c || ':' || t.o || ':' || t.v, ',' ORDER BY t.c, t.o COLLATE "C"), ''))::uuid
                FROM unnest(class_ids, obises, versions) AS t(c, o, v)
            $$;

            CREATE FUNCTION dc.firmware_objects_fingerprint(owner_id uuid) RETURNS uuid
            LANGUAGE sql VOLATILE AS $$
                SELECT dc.object_list_fingerprint(array_agg(class_id), array_agg(obis), array_agg(version::integer))
                FROM dc.firmware_cosem_object WHERE firmware_version_id = owner_id
            $$;

            CREATE FUNCTION dc.device_objects_fingerprint(owner_id uuid) RETURNS uuid
            LANGUAGE sql VOLATILE AS $$
                SELECT dc.object_list_fingerprint(array_agg(class_id), array_agg(obis), array_agg(version::integer))
                FROM dc.cosem_object WHERE device_profile_id = owner_id
            $$;
            """);

        migrationBuilder.Sql(
            """
            ALTER TABLE dc.firmware_object_list ADD COLUMN objects_fingerprint uuid;
            UPDATE dc.firmware_object_list SET objects_fingerprint = dc.firmware_objects_fingerprint(firmware_version_id);
            ALTER TABLE dc.firmware_object_list ALTER COLUMN objects_fingerprint SET NOT NULL;

            ALTER TABLE dc.device_object_list_read ADD COLUMN objects_fingerprint uuid;
            UPDATE dc.device_object_list_read SET objects_fingerprint = dc.device_objects_fingerprint(device_profile_id);
            ALTER TABLE dc.device_object_list_read ALTER COLUMN objects_fingerprint SET NOT NULL;
            """);

        // An owner row takes the fingerprint of its rows whenever it is inserted or updated: EF writes a list before its
        // objects, the object list store writes a read record after its objects, and an ON CONFLICT DO UPDATE that met another
        // transaction's record recomputes it here instead of keeping that transaction's value.
        migrationBuilder.Sql(
            """
            CREATE FUNCTION dc.firmware_object_list_fingerprint_on_write() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                NEW.objects_fingerprint := dc.firmware_objects_fingerprint(NEW.firmware_version_id);
                RETURN NEW;
            END
            $$;

            CREATE TRIGGER firmware_object_list_fingerprint_on_write BEFORE INSERT OR UPDATE ON dc.firmware_object_list
            FOR EACH ROW EXECUTE FUNCTION dc.firmware_object_list_fingerprint_on_write();

            CREATE FUNCTION dc.device_object_list_read_fingerprint_on_write() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                NEW.objects_fingerprint := dc.device_objects_fingerprint(NEW.device_profile_id);
                RETURN NEW;
            END
            $$;

            CREATE TRIGGER device_object_list_read_fingerprint_on_write BEFORE INSERT OR UPDATE ON dc.device_object_list_read
            FOR EACH ROW EXECUTE FUNCTION dc.device_object_list_read_fingerprint_on_write();
            """);

        // Once per statement, for the owners the statement touched. A trigger with transition tables fires on one event only,
        // so each object table has three triggers over one function. An owner that is gone (a cascade delete) updates nothing.
        migrationBuilder.Sql(
            """
            CREATE FUNCTION dc.firmware_cosem_object_fingerprint_refresh() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    UPDATE dc.firmware_object_list l SET objects_fingerprint = dc.firmware_objects_fingerprint(l.firmware_version_id)
                    WHERE l.firmware_version_id IN (SELECT DISTINCT firmware_version_id FROM new_rows);
                ELSIF TG_OP = 'DELETE' THEN
                    UPDATE dc.firmware_object_list l SET objects_fingerprint = dc.firmware_objects_fingerprint(l.firmware_version_id)
                    WHERE l.firmware_version_id IN (SELECT DISTINCT firmware_version_id FROM old_rows);
                ELSE
                    UPDATE dc.firmware_object_list l SET objects_fingerprint = dc.firmware_objects_fingerprint(l.firmware_version_id)
                    WHERE l.firmware_version_id IN (SELECT firmware_version_id FROM new_rows UNION SELECT firmware_version_id FROM old_rows);
                END IF;
                RETURN NULL;
            END
            $$;

            CREATE TRIGGER firmware_cosem_object_fingerprint_on_insert AFTER INSERT ON dc.firmware_cosem_object
            REFERENCING NEW TABLE AS new_rows
            FOR EACH STATEMENT EXECUTE FUNCTION dc.firmware_cosem_object_fingerprint_refresh();

            CREATE TRIGGER firmware_cosem_object_fingerprint_on_update AFTER UPDATE ON dc.firmware_cosem_object
            REFERENCING OLD TABLE AS old_rows NEW TABLE AS new_rows
            FOR EACH STATEMENT EXECUTE FUNCTION dc.firmware_cosem_object_fingerprint_refresh();

            CREATE TRIGGER firmware_cosem_object_fingerprint_on_delete AFTER DELETE ON dc.firmware_cosem_object
            REFERENCING OLD TABLE AS old_rows
            FOR EACH STATEMENT EXECUTE FUNCTION dc.firmware_cosem_object_fingerprint_refresh();

            CREATE FUNCTION dc.cosem_object_fingerprint_refresh() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    UPDATE dc.device_object_list_read r SET objects_fingerprint = dc.device_objects_fingerprint(r.device_profile_id)
                    WHERE r.device_profile_id IN (SELECT DISTINCT device_profile_id FROM new_rows);
                ELSIF TG_OP = 'DELETE' THEN
                    UPDATE dc.device_object_list_read r SET objects_fingerprint = dc.device_objects_fingerprint(r.device_profile_id)
                    WHERE r.device_profile_id IN (SELECT DISTINCT device_profile_id FROM old_rows);
                ELSE
                    UPDATE dc.device_object_list_read r SET objects_fingerprint = dc.device_objects_fingerprint(r.device_profile_id)
                    WHERE r.device_profile_id IN (SELECT device_profile_id FROM new_rows UNION SELECT device_profile_id FROM old_rows);
                END IF;
                RETURN NULL;
            END
            $$;

            CREATE TRIGGER cosem_object_fingerprint_on_insert AFTER INSERT ON dc.cosem_object
            REFERENCING NEW TABLE AS new_rows
            FOR EACH STATEMENT EXECUTE FUNCTION dc.cosem_object_fingerprint_refresh();

            CREATE TRIGGER cosem_object_fingerprint_on_update AFTER UPDATE ON dc.cosem_object
            REFERENCING OLD TABLE AS old_rows NEW TABLE AS new_rows
            FOR EACH STATEMENT EXECUTE FUNCTION dc.cosem_object_fingerprint_refresh();

            CREATE TRIGGER cosem_object_fingerprint_on_delete AFTER DELETE ON dc.cosem_object
            REFERENCING OLD TABLE AS old_rows
            FOR EACH STATEMENT EXECUTE FUNCTION dc.cosem_object_fingerprint_refresh();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER cosem_object_fingerprint_on_delete ON dc.cosem_object;
            DROP TRIGGER cosem_object_fingerprint_on_update ON dc.cosem_object;
            DROP TRIGGER cosem_object_fingerprint_on_insert ON dc.cosem_object;
            DROP FUNCTION dc.cosem_object_fingerprint_refresh();

            DROP TRIGGER firmware_cosem_object_fingerprint_on_delete ON dc.firmware_cosem_object;
            DROP TRIGGER firmware_cosem_object_fingerprint_on_update ON dc.firmware_cosem_object;
            DROP TRIGGER firmware_cosem_object_fingerprint_on_insert ON dc.firmware_cosem_object;
            DROP FUNCTION dc.firmware_cosem_object_fingerprint_refresh();

            DROP TRIGGER device_object_list_read_fingerprint_on_write ON dc.device_object_list_read;
            DROP FUNCTION dc.device_object_list_read_fingerprint_on_write();
            DROP TRIGGER firmware_object_list_fingerprint_on_write ON dc.firmware_object_list;
            DROP FUNCTION dc.firmware_object_list_fingerprint_on_write();

            ALTER TABLE dc.device_object_list_read DROP COLUMN objects_fingerprint;
            ALTER TABLE dc.firmware_object_list DROP COLUMN objects_fingerprint;

            DROP FUNCTION dc.device_objects_fingerprint(uuid);
            DROP FUNCTION dc.firmware_objects_fingerprint(uuid);
            DROP FUNCTION dc.object_list_fingerprint(integer[], text[], integer[]);
            """);
    }
}
