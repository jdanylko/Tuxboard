-- Removes duplicate widget settings so the unique index
-- UX_WidgetSetting_WidgetPlacementId_WidgetDefaultId can be created.
--
-- Run it against the Tuxboard database BEFORE applying the migration that adds that index.
-- Replace [dbo] if you configured a different TuxboardConfig.Schema.
--
-- Idempotent: once there are no duplicates, a second run deletes nothing.
--
-- For each (WidgetPlacementId, WidgetDefaultId) it keeps one row: a value the user changed from the
-- widget default if there is one, otherwise the row with the lowest WidgetSettingId.

WITH Ranked AS (
    SELECT s.WidgetSettingId,
           ROW_NUMBER() OVER (
               PARTITION BY s.WidgetPlacementId, s.WidgetDefaultId
               ORDER BY CASE WHEN s.[Value] <> d.DefaultValue THEN 0 ELSE 1 END,
                        s.WidgetSettingId) AS RowNumber
    FROM [dbo].[WidgetSetting] AS s
    LEFT JOIN [dbo].[WidgetDefault] AS d ON d.WidgetDefaultId = s.WidgetDefaultId
)
DELETE FROM [dbo].[WidgetSetting]
WHERE WidgetSettingId IN (SELECT WidgetSettingId FROM Ranked WHERE RowNumber > 1);
