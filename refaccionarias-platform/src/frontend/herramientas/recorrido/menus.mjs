// RECORRIDO DE MENÚS POR ROL (IT-052): una persona por cada rol de origen del servidor (el administrador copia el rol y asigna la
// copia, DEC-080 y DEC-159). Lo que se comprueba tras el guion del navegador (`navegador/menus.mjs`).
import { comprueba, igual, limpieza } from './comun.mjs';
import { copiaDeRol, usuarioConClave } from './sembrar.mjs';

export const ROLES_DE_ORIGEN = [
  ['cajero', 'Cajero'],
  ['vendedor', 'Vendedor'],
  ['supervisor', 'Supervisor'],
  ['gerente', 'Gerente de sucursal'],
  ['almacenista', 'Almacenista'],
  ['comprador', 'Comprador'],
  ['administrativo', 'Administrativo'],
  ['direccion', 'Dirección (consulta)'],
  ['administrador', 'Administrador de empresa'],
];

export async function preparar(c, s) {
  const personas = [];
  for (const [acceso, nombre] of ROLES_DE_ORIGEN) {
    const copia = await copiaDeRol(c, s, nombre, `Copia de ${nombre}`);
    const u = await usuarioConClave(
      c,
      s.admin,
      s.empresaId,
      `menu${acceso}`,
      `Prueba ${nombre}`,
      copia.id,
    );
    personas.push({ rol: nombre, acceso: u.acceso, contrasena: u.contrasena });
  }
  return { personas };
}

export async function comprobar({ v }) {
  const menus = v.datos.menus ?? {};
  for (const [, nombre] of ROLES_DE_ORIGEN) {
    const rol = menus[nombre];
    comprueba(`${nombre}: el guion lo recorrió`, Boolean(rol));
    if (!rol) continue;
    comprueba(
      `${nombre}: tiene secciones en el menú`,
      !rol.sinSecciones && rol.secciones.length > 0,
      JSON.stringify(rol.secciones.map((x) => x.donde)),
    );
    for (const sec of rol.secciones) {
      // «Seguimiento» lleva el número de pendientes en su nombre accesible y su guion blando lo parte en dos renglones exactos.
      const seguimiento = sec.donde.split(',')[0] === 'Seguimiento';
      comprueba(
        `${nombre}: el rótulo «${sec.donde}» del riel no se parte a media palabra`,
        seguimiento
          ? sec.renglonesDelRotulo === 2
          : sec.renglonesDelRotulo === 1 || ['Administración', 'Existencias'].includes(sec.donde),
        `renglones=${sec.renglonesDelRotulo}`,
      );
    }
    for (const sec of rol.secciones)
      for (const x of [sec, ...sec.subsecciones]) {
        igual(`${nombre}: «${x.donde}» sin texto de pendiente`, x.pendiente, false);
        igual(`${nombre}: «${x.donde}» no está vacía`, x.vacia, false);
      }
    console.log(
      `Menú de ${nombre}:`,
      rol.secciones
        .map(
          (x) =>
            x.donde +
            (x.subsecciones.length
              ? ` [${x.subsecciones.map((y) => y.donde.split(' > ')[1]).join(', ')}]`
              : ''),
        )
        .join(' · '),
    );
  }
  limpieza(v, 'menús');
}
