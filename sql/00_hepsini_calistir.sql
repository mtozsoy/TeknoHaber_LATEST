-- Veritabanını sıfırdan kurar. sql/ klasöründen çalıştırılır:
--   sqlcmd -S .\SQLEXPRESS -E -C -I -b -f 65001 -v VeritabaniAdi=TeknoHaberDB OrnekVeri=06_ornek_veri.sql -i 00_hepsini_calistir.sql
-- DİKKAT: Aynı adlı veritabanı varsa silinip yeniden kurulur.
:on error exit
:r 01_veritabani_olustur.sql
GO
USE [$(VeritabaniAdi)];
GO
:r 02_tablolar.sql
GO
:r 03_indeksler_gorunumler.sql
GO
:r 04_sakli_yordamlar.sql
GO
:r 05_tetikleyiciler.sql
GO
:r $(OrnekVeri)
GO
