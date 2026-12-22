-- Sugerencia 1759 (Laura, aceptada por Carlos 22/12/26): favoritos en el menú lateral de Nesto (grupo «Favoritos» arriba del todo,
-- como el «Acceso rápido» del Explorador de Windows). Cada usuario guarda los suyos en el parámetro de usuario NavegacionLateralFavoritos:
-- huellas de 6 caracteres de la CLAVE de cada entrada del menú separadas por «;» (FavoritosMenu en Infrastructure), como mucho 20
-- (139 caracteres, cabe en el char(162) de Valor). Lo guarda el propio panel al añadir o quitar un favorito.
-- Fila «(defecto)» = '' (sin favoritos). Sin esta fila Nesto no falla: no hay favoritos ni se ofrece «Añadir a favoritos» (y cada
-- arranque deja en ELMAH «NavegacionLateral: leer NavegacionLateralFavoritos»), porque la API no puede crear la fila de cada usuario
-- al leerla ni guardarla.
-- No es un permiso: es una preferencia de pantalla.
-- Sin GRANT: ParametrosUsuario ya lo lee y escribe NestoAPI. Idempotente: se puede repetir sin miedo.
-- Lanzar en la BD NV (NestoConnection). SIN LANZAR a 22/12/26.

-- Antes
SELECT Empresa, Clave, Usuario, Valor, Usuario2, [Fecha Modificación]
FROM ParametrosUsuario
WHERE Empresa = '1' AND Clave = 'NavegacionLateralFavoritos';

IF NOT EXISTS (SELECT 1 FROM ParametrosUsuario WHERE Empresa = '1' AND Usuario = '(defecto)' AND Clave = 'NavegacionLateralFavoritos')
BEGIN
    INSERT INTO ParametrosUsuario (Empresa, Clave, Usuario, Valor, Usuario2, [Fecha Modificación])
    VALUES ('1', 'NavegacionLateralFavoritos', '(defecto)', '', 'Sugerencia1759', GETDATE());
END
GO

-- Después
SELECT Empresa, Clave, Usuario, Valor, Usuario2, [Fecha Modificación]
FROM ParametrosUsuario
WHERE Empresa = '1' AND Clave = 'NavegacionLateralFavoritos';
