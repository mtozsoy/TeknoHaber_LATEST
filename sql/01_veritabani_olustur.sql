-- Veritabanını siler ve yeniden oluşturur. Yalnız yerelde kullanılır; hostingde veritabanını panel oluşturur.
:on error exit
SET NOCOUNT ON;
USE master;
GO
-- Koruma: yanlış ad verilirse başka bir veritabanı silinmesin.
IF N'$(VeritabaniAdi)' NOT LIKE N'TeknoHaberDB%'
    THROW 50000, N'Veritabani adi TeknoHaberDB ile baslamali. Hicbir sey silinmedi.', 1;
GO
IF DB_ID(N'$(VeritabaniAdi)') IS NOT NULL
BEGIN
    ALTER DATABASE [$(VeritabaniAdi)] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [$(VeritabaniAdi)];
END;
GO
CREATE DATABASE [$(VeritabaniAdi)] COLLATE Turkish_CI_AS;
GO
