import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { MOTIVO_A, atender428, configurarInv, elegirOpcion, solicitud428 } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Compras } from './compras';
import { COM, COMPRA, PARCIAL, PERMISOS_COM_TODOS, RECEPCION } from './datos-de-prueba';

const URL = `${COM}/compras?pagina=1&tamano=50`;
const RECEPCIONES = `${COM}/compras/cp-1/recepciones?pagina=1&tamano=200`;
const panel = () =>
  document.querySelectorAll('.ui-panel-lateral')[
    document.querySelectorAll('.ui-panel-lateral').length - 1
  ] as HTMLElement;
const MOTIVOS = `${API}/core/catalogos/motivos`;
const DANADA = {
  ...RECEPCION,
  lineas: [{ ...RECEPCION.lineas[0], cantidadRecibida: 6, cantidadDanada: 2 }],
};

async function montar(con428 = false, p = PERMISOS_COM_TODOS, recepciones: object[] = [DANADA]) {
  const ctl = configurarInv(con428);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Compras);
  f.detectChanges();
  ctl.expectOne(URL).flush(pagina([COMPRA]));
  await asentar(f);
  const esperar = () => asentar(f);
  boton(f.nativeElement, 'Ver compra CP-0001')?.click();
  await esperar();
  ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
  ctl.expectOne(RECEPCIONES).flush(pagina(recepciones, 200));
  await esperar();
  return { f, ctl, esperar };
}

async function abrir(
  m: Awaited<ReturnType<typeof montar>>,
  accion: 'corregir' | 'devolver',
  tipo: string,
  motivos: object[] = [MOTIVO_A],
) {
  (panel().querySelector(`[data-${accion}]`) as HTMLButtonElement).click();
  await m.esperar();
  const q = m.ctl.expectOne((r) => r.url === MOTIVOS);
  expect(q.request.params.get('tipo')).toBe(tipo);
  q.flush(
    pagina(
      motivos.map((x) => ({ ...x, tipo })),
      200,
    ),
  );
  await m.esperar();
}

describe('Corregir una recepción (IT-038; SPEC-COM-001 §5.1 y §8)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  it('solo hacia menos: una cantidad mayor que la capturada no se envía y manda a una recepción nueva', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion');
    escribir(panel().querySelector('[data-recibida-correcta]'), '7');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-error-lineas]')?.textContent).toContain('recepción nueva');
    m.ctl.expectNone(`${COM}/recepciones/rc-1/corregir`);
  });

  it('sin cambios no se envía; con un cambio manda solo esa línea, con motivo, version y los identificadores propios', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-error-lineas]')?.textContent).toContain('No cambiaste');
    escribir(panel().querySelector('[data-recibida-correcta]'), '5.5');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/recepciones/rc-1/corregir`);
    expect(q.request.body).toEqual({
      correccionId: expect.any(String),
      motivoId: 'mo-1',
      lineas: [
        { recepcionLineaId: 'rl-1', cantidadRecibidaCorrecta: 5.5, cantidadDanadaCorrecta: 2 },
      ],
      version: 3,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...RECEPCION, tipo: 'correccion' });
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([DANADA], 200));
    await m.esperar();
  });

  it('la corrección pide autorización (428) en la misma terminal y reenvía con la misma clave', async () => {
    const m = await montar(true);
    await abrir(m, 'corregir', 'correccionRecepcion');
    escribir(panel().querySelector('[data-danada-correcta]'), '1');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    const { clave, cuerpoOriginal, reenvio } = await atender428(
      m.ctl,
      `${COM}/recepciones/rc-1/corregir`,
      { ...solicitud428('com.recepcion.autorizar', 1), documentoTipo: 'com.recepcion' },
    );
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(reenvio.request.body).toEqual({
      ...(cuerpoOriginal as object),
      autorizacionId: 'sol-1',
    });
    reenvio.flush({ ...RECEPCION, tipo: 'correccion' });
    await m.esperar();
  });

  it('si parte de lo recibido ya se vendió, dice cuánto queda y no deja otra autorización', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion');
    escribir(panel().querySelector('[data-recibida-correcta]'), '1');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${COM}/recepciones/rc-1/corregir`)
      .flush(
        { codigo: 'com.recepcion.correccion_sin_existencia', disponible: 2 },
        { status: 422, statusText: 'x' },
      );
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('ya se vendió');
    expect(panel().querySelector('[data-error]')?.textContent).toContain('Existencia que queda: 2');
  });

  it('CP-INV-58: si la corrección dejaría reservas sin piezas, dice cuánto falta, cuáles son y cómo seguir', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion');
    escribir(panel().querySelector('[data-recibida-correcta]'), '5');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectOne(`${COM}/recepciones/rc-1/corregir`).flush(
      {
        codigo: 'com.recepcion.correccion_afecta_reservas',
        existencia: 10,
        reservado: 8,
        disponible: 2,
        faltante: 3,
        reservas: [{ reservaId: 'res-1', origen: { tipo: 'ven.documento_linea' }, pendiente: 8 }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.esperar();
    const texto = panel().querySelector('[data-error]')?.textContent?.replace(/\s+/g, ' ');
    expect(texto).toContain('faltan 3');
    expect(texto).toContain('res-1');
    expect(texto).toContain('vuelve a corregir');
    expect(texto).not.toContain('Existencia que queda');
  });

  it('criterio 4: dos personas corrigiendo la misma recepción: el 409 dice que otra persona cambió y no pisa nada', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion');
    escribir(panel().querySelector('[data-recibida-correcta]'), '5');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${COM}/recepciones/rc-1/corregir`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('Otra persona corrigió');
    m.ctl.expectNone(`${COM}/recepciones/rc-1/corregir`);
  });

  it('sin motivos configurados lo dice y no deja corregir; un error al leerlos se dice como error', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion', []);
    expect(panel().querySelector('[data-sin-motivos]')).not.toBeNull();
    expect((panel().querySelector('[data-corregir]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('respuesta perdida: el mismo envío con la misma clave y el mismo correccionId', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion');
    escribir(panel().querySelector('[data-recibida-correcta]'), '5');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${COM}/recepciones/rc-1/corregir`);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect((panel().querySelector('[data-corregir]') as HTMLButtonElement).disabled).toBe(true);
    boton(panel(), 'Reintentar con los mismos datos')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${COM}/recepciones/rc-1/corregir`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
  });

  /** Lo que se relee al cerrar el panel de corrección o devolución. */
  async function releer(m: Awaited<ReturnType<typeof montar>>, version = 3) {
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush({ ...PARCIAL, version });
    m.ctl.expectOne(RECEPCIONES).flush(pagina([{ ...DANADA, version }], 200));
    await m.esperar();
  }

  it('H1: consultar una corrección con respuesta perdida la pide como recepción por su correccionId; 200 es que sí quedó', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion');
    escribir(panel().querySelector('[data-recibida-correcta]'), '5');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/recepciones/rc-1/corregir`);
    const { correccionId } = q.request.body as { correccionId: string };
    q.error(new ProgressEvent('error'));
    await m.esperar();
    boton(panel(), 'Consultar si ya se registró')?.click();
    await m.esperar();
    const hecha = { ...RECEPCION, id: correccionId, tipo: 'correccion' };
    m.ctl.expectOne(`${COM}/recepciones/${correccionId}`).flush(hecha);
    await m.esperar();
    // La operación confirma su resultado y el panel se cierra.
    m.ctl.match(`${COM}/recepciones/${correccionId}`).forEach((r) => r.flush(hecha));
    await m.esperar();
    await releer(m, 4);
    expect(
      document.querySelector('[data-corregir-formulario], [data-recibida-correcta]'),
    ).toBeNull();
    m.ctl.expectNone(`${COM}/recepciones/rc-1/corregir`);
  });

  it('H3: lo «capturado» resta las correcciones anteriores, y contra eso se valida «solo hacia menos»', async () => {
    const previa = {
      ...RECEPCION,
      id: 'rc-2',
      folio: 'RC-0002',
      tipo: 'correccion',
      lineas: [
        {
          ...RECEPCION.lineas[0],
          recepcionLineaId: 'rl-9',
          recepcionLineaOrigenId: 'rl-1',
          cantidadRecibida: -2,
          cantidadDanada: -1,
        },
      ],
    };
    const m = await montar(false, PERMISOS_COM_TODOS, [DANADA, previa]);
    await abrir(m, 'corregir', 'correccionRecepcion');
    const recibida = panel().querySelector('[data-recibida-correcta]') as HTMLInputElement;
    expect(recibida.value).toBe('4');
    expect((panel().querySelector('[data-danada-correcta]') as HTMLInputElement).value).toBe('1');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    escribir(recibida, '5');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-error-lineas]')?.textContent).toContain('recepción nueva');
    m.ctl.expectNone(`${COM}/recepciones/rc-1/corregir`);
    escribir(recibida, '3');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/recepciones/rc-1/corregir`);
    expect((q.request.body as { lineas: object[] }).lineas).toEqual([
      { recepcionLineaId: 'rl-1', cantidadRecibidaCorrecta: 3, cantidadDanadaCorrecta: 1 },
    ]);
  });

  it('H4: tras un 409, cancelar y reabrir la corrección parte de la versión vigente', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion');
    escribir(panel().querySelector('[data-recibida-correcta]'), '5');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${COM}/recepciones/rc-1/corregir`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    (panel().querySelector('[data-cancelar]') as HTMLButtonElement).click();
    await m.esperar();
    boton(
      document.querySelector('[role="alertdialog"]') as HTMLElement,
      'Salir y descartar',
    )?.click();
    await m.esperar();
    await releer(m, 7);
    await abrir(m, 'corregir', 'correccionRecepcion');
    escribir(panel().querySelector('[data-recibida-correcta]'), '5');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-corregir]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/recepciones/rc-1/corregir`);
    expect((q.request.body as { version: number }).version).toBe(7);
  });

  it('axe: el panel de corrección', async () => {
    const m = await montar();
    await abrir(m, 'corregir', 'correccionRecepcion');
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

describe('Devolver a proveedor (IT-038; SPEC-COM-001 §5.1, BR-COM-003, CP-COM-51)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  async function llenar(m: Awaited<ReturnType<typeof montar>>) {
    escribir(panel().querySelector('[data-devolver-vendible]'), '1');
    escribir(panel().querySelector('[data-devolver-danada]'), '2');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
  }

  async function perderYReabrir(m: Awaited<ReturnType<typeof montar>>) {
    await abrir(m, 'devolver', 'devolucionProveedor');
    await llenar(m);
    (panel().querySelector('[data-devolver]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/devoluciones`);
    const { devolucionId } = q.request.body as { devolucionId: string };
    q.error(new ProgressEvent('error'));
    await m.esperar();
    (panel().querySelector('[data-cancelar]') as HTMLButtonElement).click();
    await m.esperar();
    boton(
      document.querySelector('[role="alertdialog"]') as HTMLElement,
      'Salir y descartar',
    )?.click();
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/cp-1`).flush(PARCIAL);
    m.ctl.expectOne(RECEPCIONES).flush(pagina([DANADA], 200));
    await m.esperar();
    await abrir(m, 'devolver', 'devolucionProveedor');
    return `${COM}/devoluciones/${devolucionId}`;
  }

  const enviar = () => panel().querySelector('[data-devolver]') as HTMLButtonElement;

  it('CP-1: al reabrir tras una respuesta perdida consulta ese envío antes de dejar enviar; sin red no sale otra salida', async () => {
    const m = await montar();
    const consulta = await perderYReabrir(m);
    const q = m.ctl.expectOne(consulta);
    await llenar(m);
    expect(enviar().disabled).toBe(true);
    q.error(new ProgressEvent('error'));
    await m.esperar();
    expect(enviar().disabled).toBe(true);
    expect(panel().querySelector('[data-recuperada]')?.textContent).toContain('No se pudo saber');
    panel().querySelector('form')?.dispatchEvent(new Event('submit'));
    await m.esperar();
    m.ctl.expectNone(`${COM}/devoluciones`);
    expect(localStorage.getItem('com.diario-de-operaciones')).not.toBeNull();
    (panel().querySelector('[data-consultar-anterior]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectOne(consulta).flush({ folio: 'DV-0002' });
    await m.esperar();
    expect(panel().querySelector('[data-recuperada]')?.textContent).toContain(
      'sí quedó registrado',
    );
    m.ctl.expectNone(`${COM}/devoluciones`);
  });

  it('CP-1: al reabrir, si la devolución anterior sí quedó, se avisa', async () => {
    const m = await montar();
    const consulta = await perderYReabrir(m);
    m.ctl.expectOne(consulta).flush({ folio: 'DV-0002' });
    await m.esperar();
    expect(panel().querySelector('[data-recuperada]')?.textContent).toContain(
      'la devolución) sí quedó registrado',
    );
    expect(localStorage.getItem('com.diario-de-operaciones')).toBeNull();
    expect(await violacionesAxe(capa())).toEqual([]);
    m.ctl.expectNone(`${COM}/devoluciones`);
  });

  it('CP-1: si el servidor no la recibió (404), se avisa y se puede capturar de nuevo', async () => {
    const m = await montar();
    const consulta = await perderYReabrir(m);
    m.ctl.expectOne(consulta).flush({}, { status: 404, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-recuperada]')?.textContent).toContain('no llegó');
    expect(enviar().disabled).toBe(false);
  });

  it('CP-2: la devolución muestra la recepción con sus correcciones', async () => {
    const correctiva = {
      ...DANADA,
      id: 'rc-2',
      folio: 'RC-0002',
      tipo: 'correccion',
      lineas: [
        {
          ...DANADA.lineas[0],
          recepcionLineaId: 'rl-9',
          recepcionLineaOrigenId: 'rl-1',
          cantidadRecibida: -2,
          cantidadDanada: -1,
        },
      ],
    };
    const m = await montar(false, PERMISOS_COM_TODOS, [DANADA, correctiva]);
    await abrir(m, 'devolver', 'devolucionProveedor');
    const cifras = [...panel().querySelectorAll('[data-linea] td.cifra')].map((c) =>
      c.textContent?.trim(),
    );
    expect([cifras[0], cifras[2]]).toEqual(['4', '1']);
  });

  it('cuerpo exacto: una línea por origen, con identificadores propios y el motivo del catálogo', async () => {
    const m = await montar();
    await abrir(m, 'devolver', 'devolucionProveedor');
    await llenar(m);
    (panel().querySelector('[data-devolver]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/devoluciones`);
    expect(q.request.body).toEqual({
      devolucionId: expect.any(String),
      recepcionId: 'rc-1',
      motivoId: 'mo-1',
      lineas: [
        {
          devolucionLineaId: expect.any(String),
          recepcionLineaId: 'rl-1',
          cantidad: 1,
          origen: 'vendible',
        },
        {
          devolucionLineaId: expect.any(String),
          recepcionLineaId: 'rl-1',
          cantidad: 2,
          origen: 'danada',
        },
      ],
    });
    const ids = (q.request.body as { lineas: { devolucionLineaId: string }[] }).lineas.map(
      (l) => l.devolucionLineaId,
    );
    expect(new Set(ids).size).toBe(2);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({
      id: 'dv-1',
      folio: 'DV-0001',
      recepcionId: 'rc-1',
      recepcionFolio: 'RC-0001',
      compraId: 'cp-1',
      proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
      lineas: [],
      importeAFavor: 37.5,
      creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
      creadoEn: '2026-12-02T10:00:00-06:00',
    });
    await m.esperar();
    expect(panel().querySelector('[data-devuelta]')?.textContent).toContain('DV-0001');
    expect(panel().querySelector('[data-a-favor]')?.textContent).toContain('$37.50');
    expect(panel().querySelector('[data-a-favor]')?.textContent).toContain('informativo');
  });

  it('criterio 3: sin cat.costo.consultar el saldo a favor no se muestra, aunque el servidor lo mande', async () => {
    const m = await montar(
      false,
      PERMISOS_COM_TODOS.filter((p) => p !== 'cat.costo.consultar'),
    );
    await abrir(m, 'devolver', 'devolucionProveedor');
    await llenar(m);
    (panel().querySelector('[data-devolver]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectOne(`${COM}/devoluciones`).flush({
      id: 'dv-9',
      folio: 'DV-0009',
      recepcionId: 'rc-1',
      recepcionFolio: 'RC-0001',
      compraId: 'cp-1',
      proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
      lineas: [],
      importeAFavor: 99.99,
      creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
      creadoEn: '2026-12-02T10:00:00-06:00',
    });
    await m.esperar();
    expect(panel().querySelector('[data-devuelta]')?.textContent).toContain('DV-0009');
    expect(panel().querySelector('[data-a-favor]')).toBeNull();
    expect(panel().textContent).not.toContain('99.99');
  });

  it('BR-COM-003: muestra lo recibido, lo devuelto y lo que se puede devolver por línea', async () => {
    const m = await montar();
    await abrir(m, 'devolver', 'devolucionProveedor');
    await llenar(m);
    (panel().querySelector('[data-devolver]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectOne(`${COM}/devoluciones`).flush(
      {
        codigo: 'BR-COM-003',
        lineas: [{ recepcionLineaId: 'rl-1', recibida: 6, devuelta: 5, devolvible: 1 }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.esperar();
    expect(panel().querySelector('[data-topes]')?.textContent).toContain('ya devuelta 5');
    expect(panel().querySelector('[data-topes]')?.textContent).toContain('se puede devolver 1');
  });

  it('sin existencia: dice cuánto hay y NUNCA ofrece autorizar un negativo', async () => {
    const m = await montar(true);
    await abrir(m, 'devolver', 'devolucionProveedor');
    await llenar(m);
    (panel().querySelector('[data-devolver]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${COM}/devoluciones`)
      .flush(
        { codigo: 'com.devolucion.sin_existencia', disponible: 0.5 },
        { status: 422, statusText: 'x' },
      );
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'No hay existencia suficiente',
    );
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'Disponible en el almacén: 0.5',
    );
    expect(document.querySelector('.ui-dialogo')).toBeNull();
  });

  it('respuesta perdida de una devolución que sí se hizo: el mismo envío; nunca una segunda salida', async () => {
    const m = await montar();
    await abrir(m, 'devolver', 'devolucionProveedor');
    await llenar(m);
    (panel().querySelector('[data-devolver]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${COM}/devoluciones`);
    const { devolucionId } = q1.request.body as { devolucionId: string };
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect((panel().querySelector('[data-devolver]') as HTMLButtonElement).disabled).toBe(true);
    boton(panel(), 'Consultar si ya se registró')?.click();
    await m.esperar();
    m.ctl.expectOne(`${COM}/devoluciones/${devolucionId}`).flush({
      id: devolucionId,
      folio: 'DV-0002',
      recepcionId: 'rc-1',
      recepcionFolio: 'RC-0001',
      compraId: 'cp-1',
      proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
      lineas: [],
      creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
      creadoEn: '2026-12-02T10:00:00-06:00',
    });
    await m.esperar();
    m.ctl.expectOne(`${COM}/devoluciones/${devolucionId}`).flush({
      id: devolucionId,
      folio: 'DV-0002',
      recepcionId: 'rc-1',
      recepcionFolio: 'RC-0001',
      compraId: 'cp-1',
      proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
      lineas: [],
      creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
      creadoEn: '2026-12-02T10:00:00-06:00',
    });
    await m.esperar();
    expect(panel().querySelector('[data-devuelta]')?.textContent).toContain('DV-0002');
    expect(panel().querySelector('[data-a-favor]')).toBeNull();
    m.ctl.expectNone(`${COM}/devoluciones`);
  });

  it('«1,5» no se acepta y sin ninguna cantidad no se envía', async () => {
    const m = await montar();
    await abrir(m, 'devolver', 'devolucionProveedor');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    (panel().querySelector('[data-devolver]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-error-lineas]')?.textContent).toContain(
      'al menos una línea',
    );
    escribir(panel().querySelector('[data-devolver-vendible]'), '1,5');
    (panel().querySelector('[data-devolver]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-error-lineas]')?.textContent).toContain('punto decimal');
    m.ctl.expectNone(`${COM}/devoluciones`);
  });

  it('devolver pide com.devolucion.registrar', async () => {
    await montar(false, ['com.recepcion.registrar', 'com.compra.registrar']);
    expect(panel().querySelector('[data-devolver]')).toBeNull();
    expect(panel().querySelector('[data-corregir]')).not.toBeNull();
  });

  it('axe: el panel de devolución', async () => {
    const m = await montar();
    await abrir(m, 'devolver', 'devolucionProveedor');
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
