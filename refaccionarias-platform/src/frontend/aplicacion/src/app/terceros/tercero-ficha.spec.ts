import { SesionServicio } from '@nucleo';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  capa,
  campoPorEtiqueta,
  conSesion,
  escribir,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { TerceroFicha } from './tercero-ficha';
import { ANA, configurarConRuta } from '../../pruebas/ter-cat';

const T = `${API}/ter/terceros/t-1`;
const CLASIF = `${API}/ter/clasificaciones?pagina=1&tamano=200`;
const pag = (datos: object[]) => ({ datos, pagina: 1, tamano: 200, total: datos.length });
const TODOS = [
  'ter.tercero.consultar',
  'ter.tercero.crear',
  'ter.tercero.editar',
  'ter.tercero.condiciones',
  'ter.tercero.inactivar',
  'ter.tercero.bloquear',
];
const CONTACTO = {
  id: 'c-1',
  nombre: 'Ana',
  puesto: 'Compras',
  telefono: '5551234',
  telefonoAlterno: null,
  correo: null,
  preferenciaContacto: null,
  esPrincipal: true,
  consentimientoComunicaciones: false,
  consentimientoEn: null,
  activo: true,
  version: 2,
};
const OTRO = { ...CONTACTO, id: 'c-2', nombre: 'Beto', esPrincipal: false, version: 5 };

async function montar(
  permisos = TODOS,
  tercero = ANA,
  entorno: object = {},
  modulosDeLaPc?: readonly string[],
) {
  const ctl = configurarConRuta('t-1', entorno);
  const concedidos = permisos.map((permiso) => ({ permiso, limite: null }));
  if (modulosDeLaPc) {
    const sesion = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await sesion;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: concedidos, modulosDeLaPc });
    await Promise.resolve();
  } else await conSesion(ctl, concedidos);
  const f = TestBed.createComponent(TerceroFicha);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(T).flush(tercero);
  ctl.expectOne(CLASIF).flush(pag([]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function irA(m: Awaited<ReturnType<typeof montar>>, pestana: string) {
  boton(m.el, pestana)?.click();
  await asentar(m.f);
}

describe('Ficha del tercero (IT-024; SPEC-TER-001 §5.1)', () => {
  afterEach(limpiar);

  it('muestra los datos, los roles y las pestañas; con ter.tercero.condiciones aparece Condiciones', async () => {
    const m = await montar();
    expect(m.el.querySelector('#titulo-ficha')?.textContent).toContain('Ana Pérez');
    expect(m.el.querySelector('[data-datos]')?.textContent).toContain('XAXX010101000');
    for (const p of ['Datos', 'Contactos', 'Direcciones', 'Condiciones', 'Historial'])
      expect(boton(m.el, p)).not.toBeNull();
  });

  it('§9 sin ter.tercero.condiciones no hay pestaña de Condiciones ni se pide esa ruta', async () => {
    const m = await montar(TODOS.filter((p) => p !== 'ter.tercero.condiciones'));
    expect(boton(m.el, 'Condiciones')).toBeNull();
    m.ctl.expectNone(`${T}/condiciones`);
  });

  it('IT-029 C6: documentos del tercero por /core/archivos con la entidad ter_tercero; solo con ter.tercero.editar', async () => {
    const m = await montar();
    await irA(m, 'Documentos');
    const q = m.ctl.expectOne(`${API}/core/archivos?entidad=ter_tercero&entidadId=t-1`);
    q.flush([
      {
        id: 'd-1',
        nombre: 'constancia.pdf',
        tipo: 'application/pdf',
        tamano: 4096,
        creadoEn: '2026-12-01T10:00:00-06:00',
      },
    ]);
    await asentar(m.f);
    expect(m.el.textContent).toContain('constancia.pdf');
    expect(m.el.querySelector('input[type="file"]')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const sin = await montar(['ter.tercero.consultar']);
    expect(boton(sin.el, 'Documentos')).toBeNull();
    sin.ctl.expectNone((r) => r.url.includes('/core/archivos'));
  });

  it('IT-029 C6: un error al listar los documentos se dice y no se pinta como vacío', async () => {
    const m = await montar();
    await irA(m, 'Documentos');
    m.ctl
      .expectOne(`${API}/core/archivos?entidad=ter_tercero&entidadId=t-1`)
      .flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.textContent).not.toContain('Todavía no hay documentos');
  });

  it('contactos: el principal se reasigna con un PUT que lleva version y esPrincipal', async () => {
    const m = await montar();
    await irA(m, 'Contactos');
    m.ctl.expectOne(`${T}/contactos?pagina=1&tamano=200&activo=true`).flush(pag([CONTACTO, OTRO]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Principal');
    (m.el.querySelector('[data-hacer-principal]') as HTMLElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${T}/contactos/c-2`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ esPrincipal: true, version: 5 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...OTRO, esPrincipal: true });
    await asentar(m.f);
    // El servidor reasignó el principal: se vuelve a leer la lista.
    m.ctl.expectOne(`${T}/contactos?pagina=1&tamano=200&activo=true`).flush(
      pag([
        { ...CONTACTO, esPrincipal: false },
        { ...OTRO, esPrincipal: true },
      ]),
    );
  });

  it('contactos: al editar solo viaja lo cambiado; un campo vaciado va como null y el no editado no viaja', async () => {
    const m = await montar();
    await irA(m, 'Contactos');
    m.ctl.expectOne(`${T}/contactos?pagina=1&tamano=200&activo=true`).flush(pag([CONTACTO]));
    await asentar(m.f);
    boton(m.el, 'Editar a Ana')?.click();
    await asentar(m.f);
    const panel = document.querySelector('.ui-panel-lateral') as HTMLElement;
    escribir(campoPorEtiqueta(panel, 'Puesto'), '');
    escribir(campoPorEtiqueta(panel, 'Correo'), 'ana@ejemplo.test');
    boton(panel, 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${T}/contactos/c-1`);
    expect(q.request.body).toEqual({ puesto: null, correo: 'ana@ejemplo.test', version: 2 });
    expect('telefono' in q.request.body).toBe(false);
  });

  it('contactos: un contacto nuevo exige teléfono o correo antes de llamar al servidor', async () => {
    const m = await montar();
    await irA(m, 'Contactos');
    m.ctl.expectOne(`${T}/contactos?pagina=1&tamano=200&activo=true`).flush(pag([]));
    await asentar(m.f);
    (m.el.querySelector('[data-nuevo]') as HTMLElement).click();
    await asentar(m.f);
    const panel = document.querySelector('.ui-panel-lateral') as HTMLElement;
    escribir(campoPorEtiqueta(panel, 'Nombre'), 'Luis');
    boton(panel, 'Crear contacto')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${T}/contactos`);
    expect(panel.textContent).toContain('Escribe un teléfono o un correo');
    escribir(campoPorEtiqueta(panel, 'Correo'), 'luis@ejemplo.test');
    (panel.querySelector('[data-consentimiento]') as HTMLInputElement).click();
    boton(panel, 'Crear contacto')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${T}/contactos`);
    expect(q.request.body).toMatchObject({
      nombre: 'Luis',
      correo: 'luis@ejemplo.test',
      consentimientoComunicaciones: true,
    });
  });

  it('direcciones: el tipo es obligatorio y el cuerpo lleva solo campos de texto', async () => {
    const m = await montar();
    await irA(m, 'Direcciones');
    m.ctl.expectOne(`${T}/direcciones?pagina=1&tamano=200&activo=true`).flush(pag([]));
    await asentar(m.f);
    (m.el.querySelector('[data-nueva]') as HTMLElement).click();
    await asentar(m.f);
    const panel = document.querySelector('.ui-panel-lateral') as HTMLElement;
    boton(panel, 'Crear dirección')?.click();
    await asentar(m.f);
    expect(panel.textContent).toContain('Elige el tipo de dirección');
    m.ctl.expectNone(`${T}/direcciones`);
  });

  it('condiciones: guardar pide el motivo y manda el bloque con version; el porcentaje fuera de rango no sale', async () => {
    const m = await montar();
    await irA(m, 'Condiciones');
    m.ctl.expectOne(`${T}/condiciones`).flush({
      cliente: {
        listaPrecioId: null,
        descuentoPorcentaje: null,
        descuentoDesde: null,
        descuentoHasta: null,
        descuentoTope: null,
        vendedorId: null,
        version: 6,
      },
      proveedor: null,
    });
    await asentar(m.f);
    m.ctl
      .match((r) => r.url.startsWith(`${API}/cat/listas-precio`))
      .forEach((r) => r.flush(pag([])));
    m.ctl.match((r) => r.url.startsWith(`${API}/core/usuarios`)).forEach((r) => r.flush(pag([])));
    m.ctl
      .match((r) => r.url.startsWith(`${API}/core/catalogos/monedas`))
      .forEach((r) => r.flush(pag([])));
    await asentar(m.f);
    expect(m.el.querySelector('[data-bloque-proveedor]')).toBeNull();
    escribir(campoPorEtiqueta(m.el, 'Descuento (%)'), '120');
    boton(m.el, 'Guardar condiciones')?.click();
    await asentar(m.f);
    expect(m.el.textContent).toContain('entre 0 y 100');
    expect(document.querySelector('.ui-dialogo')).toBeNull();
    escribir(campoPorEtiqueta(m.el, 'Descuento (%)'), '10');
    escribir(campoPorEtiqueta(m.el, 'Tope de descuento (%)'), '15');
    boton(m.el, 'Guardar condiciones')?.click();
    await asentar(m.f);
    const dialogo = document.querySelector('.ui-dialogo') as HTMLElement;
    escribir(campoPorEtiqueta(dialogo, 'Motivo'), 'acuerdo anual');
    await asentar(m.f);
    boton(dialogo, 'Guardar condiciones')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${T}/condiciones`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body.cliente).toMatchObject({
      descuentoPorcentaje: 10,
      descuentoTope: 15,
      version: 6,
    });
    expect(q.request.body.motivo).toBe('acuerdo anual');
    expect(q.request.body.proveedor).toBeUndefined();
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('bloquear: pide el motivo y manda los valores finales con version (BR-CORE-003)', async () => {
    const m = await montar();
    (m.el.querySelector('[data-bloquear]') as HTMLElement).click();
    await asentar(m.f);
    const dialogo = document.querySelector('.ui-dialogo') as HTMLElement;
    boton(dialogo, 'Bloquear')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${T}/bloquear`); // sin motivo no sale
    escribir(campoPorEtiqueta(dialogo, 'Motivo'), 'cartera vencida');
    await asentar(m.f);
    boton(dialogo, 'Bloquear')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${T}/bloquear`);
    expect(q.request.body).toEqual({
      bloqueadoVentas: true,
      bloqueadoCompras: true,
      motivo: 'cartera vencida',
      version: 3,
    });
    q.flush({ ...ANA, bloqueadoVentas: true, bloqueadoCompras: true, version: 4 });
    await asentar(m.f);
    expect(m.el.textContent).toContain('Bloqueado para ventas');
  });

  it('inactivar y reactivar: el motivo es obligatorio y la reactivación pide confirmar', async () => {
    const m = await montar();
    (m.el.querySelector('[data-inactivar]') as HTMLElement).click();
    await asentar(m.f);
    const dialogo = document.querySelector('.ui-dialogo') as HTMLElement;
    escribir(campoPorEtiqueta(dialogo, 'Motivo'), 'duplicado');
    await asentar(m.f);
    boton(dialogo, 'Inactivar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${T}/inactivar`);
    expect(q.request.body).toEqual({ motivo: 'duplicado', version: 3 });
    q.flush({ ...ANA, estado: 'inactivo', version: 4 });
    await asentar(m.f);
    (m.el.querySelector('[data-reactivar]') as HTMLElement).click();
    await asentar(m.f);
    boton(document.querySelector('.ui-dialogo') as HTMLElement, 'Reactivar')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${T}/reactivar`).request.body).toEqual({ version: 4 });
  });

  it('BR-TER-005: el público en general no se inactiva, no se bloquea y no admite otros roles', async () => {
    const m = await montar(TODOS, { ...ANA, esPublicoGeneral: true });
    expect(m.el.querySelector('[data-inactivar]')).toBeNull();
    expect(m.el.querySelector('[data-bloquear]')).toBeNull();
    expect(m.el.querySelector('[data-agregar-rol]')).toBeNull();
  });

  it('DEC-219 H-28 A: con ter.tercero.crear sin editar se ofrece agregar solo el rol cliente, y se agrega', async () => {
    const m = await montar(['ter.tercero.consultar', 'ter.tercero.crear'], {
      ...ANA,
      roles: ['proveedor'],
    });
    expect(
      [...m.el.querySelectorAll('[data-agregar-rol]')].map((b) =>
        b.getAttribute('data-agregar-rol'),
      ),
    ).toEqual(['cliente']);
    expect(m.el.querySelector('[data-editar]')).toBeNull();
    expect(m.el.querySelector('[data-quitar-rol]')).toBeNull();
    (m.el.querySelector('[data-agregar-rol="cliente"]') as HTMLElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${T}/roles`);
    expect(q.request.body).toEqual({ rol: 'cliente', version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('DEC-219 H-28 A: con editar sin crear se ofrecen los demás roles y quitar, no el de cliente', async () => {
    const m = await montar(['ter.tercero.consultar', 'ter.tercero.editar'], {
      ...ANA,
      roles: ['proveedor', 'prospecto'],
    });
    expect(m.el.querySelector('[data-agregar-rol]')).toBeNull();
    expect(m.el.querySelectorAll('[data-quitar-rol]').length).toBe(2);
  });

  it('DEC-219 H-28 A: solo con consultar no se ofrece agregar ni quitar roles', async () => {
    const m = await montar(['ter.tercero.consultar'], {
      ...ANA,
      roles: ['proveedor', 'prospecto'],
    });
    expect(m.el.querySelector('[data-agregar-rol]')).toBeNull();
    expect(m.el.querySelector('[data-quitar-rol]')).toBeNull();
  });

  it('DEC-219 H-29 A: con ter.tercero.editar_contacto sin editar se ofrece Nuevo contacto y no los datos del tercero', async () => {
    const m = await montar(['ter.tercero.consultar', 'ter.tercero.editar_contacto']);
    await irA(m, 'Contactos');
    m.ctl.expectOne(`${T}/contactos?pagina=1&tamano=200&activo=true`).flush(pag([CONTACTO]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Nuevo contacto');
    expect(m.el.querySelector('[data-editar]')).toBeNull();
  });

  it('DEC-219 H-29 A: solo con consultar no se ofrece Nuevo contacto', async () => {
    const m = await montar(['ter.tercero.consultar']);
    await irA(m, 'Contactos');
    m.ctl.expectOne(`${T}/contactos?pagina=1&tamano=200&activo=true`).flush(pag([CONTACTO]));
    await asentar(m.f);
    expect(m.el.textContent).not.toContain('Nuevo contacto');
  });

  it('quitar un rol: confirma y manda DELETE con ?version=', async () => {
    const m = await montar(TODOS, { ...ANA, roles: ['cliente', 'proveedor'] });
    (m.el.querySelector('[data-quitar-rol="proveedor"]') as HTMLElement).click();
    await asentar(m.f);
    boton(document.querySelector('.ui-dialogo') as HTMLElement, 'Quitar rol')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === `${T}/roles/proveedor`);
    expect(q.request.method).toBe('DELETE');
    expect(q.request.params.get('version')).toBe('3');
  });

  it('§6.3 historial: una sección con error no tumba a las demás', async () => {
    const m = await montar();
    await irA(m, 'Historial');
    m.ctl.expectOne(`${T}/historial?pagina=1&tamano=20`).flush({
      tercero: { id: 't-1', nombre: 'Ana Pérez' },
      secciones: [
        {
          modulo: 'ven',
          titulo: 'Ventas',
          total: 1,
          pagina: 1,
          tamano: 20,
          elementos: [
            {
              tipo: 'venta',
              id: 'v1',
              folio: 'V-1',
              fecha: '2026-12-01T10:00:00-06:00',
              resumen: '2 partidas',
              importe: 150,
              estado: 'pagada',
            },
          ],
        },
        {
          modulo: 'fin',
          titulo: 'Cobranza',
          total: 0,
          pagina: 1,
          tamano: 20,
          elementos: [],
          error: 'no-disponible',
        },
      ],
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-modulo="ven"]')?.textContent).toContain('V-1');
    expect(m.el.querySelector('[data-modulo="fin"] [data-no-disponible]')).not.toBeNull();
  });

  it('IT-102: un módulo con dos secciones (ventas y anticipos) muestra las dos', async () => {
    const m = await montar();
    await irA(m, 'Historial');
    const seccion = (titulo: string, folio: string) => ({
      modulo: 'ven',
      titulo,
      total: 1,
      pagina: 1,
      tamano: 20,
      elementos: [
        {
          tipo: 'x',
          id: folio,
          folio,
          fecha: '2026-12-01T10:00:00-06:00',
          resumen: 'prueba',
          importe: 150,
          estado: 'vigente',
        },
      ],
    });
    m.ctl.expectOne(`${T}/historial?pagina=1&tamano=20`).flush({
      tercero: { id: 't-1', nombre: 'Ana Pérez' },
      secciones: [seccion('Ventas', 'V-1'), seccion('Anticipos', 'AN-1')],
    });
    await asentar(m.f);
    expect(m.el.querySelector('section[aria-label="Ventas"]')?.textContent).toContain('V-1');
    expect(m.el.querySelector('section[aria-label="Anticipos"]')?.textContent).toContain('AN-1');
  });

  it('D-12: la sección de un módulo deshabilitado se muestra y dice que es de solo lectura', async () => {
    const m = await montar();
    await irA(m, 'Historial');
    const base = { total: 0, pagina: 1, tamano: 20, elementos: [] };
    m.ctl.expectOne(`${T}/historial?pagina=1&tamano=20`).flush({
      tercero: { id: 't-1', nombre: 'Ana Pérez' },
      secciones: [
        { ...base, modulo: 'ven', titulo: 'Ventas', soloLectura: true },
        { ...base, modulo: 'fin', titulo: 'Cobranza', soloLectura: false },
      ],
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-modulo="ven"] h4')?.textContent).toContain('Ventas (0)');
    expect(m.el.querySelector('[data-modulo="ven"] [data-solo-lectura]')?.textContent).toContain(
      'Solo lectura',
    );
    expect(m.el.querySelector('[data-modulo="fin"] [data-solo-lectura]')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('§14.2: la clave externa se muestra solo si el tercero la tiene', async () => {
    const sin = await montar();
    expect(sin.el.querySelector('[data-clave-externa]')).toBeNull();
    TestBed.resetTestingModule();
    const m = await montar(TODOS, { ...ANA, claveExterna: 'CLI-007' } as typeof ANA);
    expect(m.el.querySelector('[data-clave-externa]')?.textContent).toContain('CLI-007');
  });

  it('axe: la ficha y cada pestaña no tienen violaciones', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await irA(m, 'Contactos');
    m.ctl.expectOne(`${T}/contactos?pagina=1&tamano=200&activo=true`).flush(pag([CONTACTO]));
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});

describe('Datos fiscales desde la ficha (IT-148; SPEC-FIS-001, FR-FIS-001)', () => {
  afterEach(limpiar);

  const EMITIR = [...TODOS, 'fis.factura.emitir'];
  const CLIENTE: typeof ANA = { ...ANA, roles: ['cliente'], esPublicoGeneral: false };
  const FIS = { banderas: { fis: true } };
  const accion = (el: HTMLElement) => el.querySelector<HTMLButtonElement>('[data-datos-fiscales]');

  it('abre el formulario del receptor de ese tercero', async () => {
    const m = await montar(EMITIR, CLIENTE, FIS);
    accion(m.el)!.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/fis/receptores/t-1`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await asentar(m.f);
    expect(campoPorEtiqueta(capa(), 'RFC')).not.toBeNull();
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('no se ofrece si la PC no admite el módulo fis', async () => {
    const m = await montar(EMITIR, CLIENTE, FIS, ['ter']);
    expect(accion(m.el)).toBeNull();
  });

  it.each([
    ['con la bandera `fis` apagada', EMITIR, CLIENTE, {}],
    ['sin fis.factura.emitir', TODOS, CLIENTE, FIS],
    ['si no es cliente', EMITIR, { ...CLIENTE, roles: ['proveedor' as const] }, FIS],
    ['en el público en general', EMITIR, { ...CLIENTE, esPublicoGeneral: true }, FIS],
  ])('no se ofrece %s', async (_caso, p, tercero, entorno) => {
    const m = await montar(p, tercero, entorno);
    expect(accion(m.el)).toBeNull();
  });
});

describe('IT-637: posibles duplicados en la ficha (SPEC-TER-001 §5)', () => {
  afterEach(limpiar);

  it('con ter.tercero.crear hay pestaña Duplicados y consulta la ficha actual', async () => {
    const m = await montar();
    await irA(m, 'Duplicados');
    m.ctl.expectOne(`${T}/duplicados`).flush({ coincidencias: [] });
    await asentar(m.f);
    expect(m.el.textContent).toContain('Sin coincidencias');
    m.ctl.verify();
  });

  it('sin ter.tercero.crear no hay pestaña Duplicados ni se pide la ruta', async () => {
    const m = await montar(TODOS.filter((p) => p !== 'ter.tercero.crear'));
    expect(boton(m.el, 'Duplicados')).toBeNull();
    m.ctl.expectNone(`${T}/duplicados`);
  });

  it('el público en general no ofrece la pestaña Duplicados (DEC-265 D1)', async () => {
    const m = await montar(TODOS, { ...ANA, esPublicoGeneral: true });
    expect(boton(m.el, 'Duplicados')).toBeNull();
  });

  it('un fallo de duplicados no afecta a las demás pestañas', async () => {
    const m = await montar();
    await irA(m, 'Duplicados');
    m.ctl
      .expectOne(`${T}/duplicados`)
      .flush({ codigo: 'core.error' }, { status: 500, statusText: 'Error' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.textContent).not.toContain('Sin coincidencias');
    await irA(m, 'Datos');
    expect(m.el.querySelector('[data-datos]')?.textContent).toContain('XAXX010101000');
    m.ctl.verify();
  });
});
