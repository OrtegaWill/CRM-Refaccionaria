import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PRESENTADOR_DE_AUTORIZACION, formatearFechaHora } from '@nucleo';
import { NotificacionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  esperarPeticion,
  limpiar,
} from '../../../pruebas/aplicacion';
import { crearPresentador } from '../../autorizacion/presentador';
import { SaltosDeFoliosPantalla } from './saltos-de-folios';

// Literales propios del contrato de IT-1324 (L4). Datos ficticios.
const LISTA = `${API}/syn/saltos-de-folios`;
const FIRMA = `${API}/syn/saltos-de-folios/salto-1/firma`;
const APROBAR = `${API}/core/autorizaciones/sol-1/aprobar`;
const PERMISO = { permiso: 'syn.salto_folios.solicitar', limite: null };
const AVISO =
  'Falta aplicar el salto de folios. La venta no se detiene: los folios nuevos pueden repetir los ya impresos antes de la restauración.';
const PENDIENTE = {
  id: 'salto-1',
  estado: 'pendiente',
  creadoEn: '2026-12-30T16:00:00Z',
  totalFolios: 25,
  series: [
    { tipoDocumento: 'venta', desde: 1001, hasta: 1020 },
    { tipoDocumento: 'cotizacion', desde: 51, hasta: 55 },
  ],
  solicitadoPor: null,
  firmadoPor: null,
  firmadoEn: null,
  usadoEn: null,
  operador: null,
};
const FIRMADO = {
  ...PENDIENTE,
  estado: 'firmado',
  solicitadoPor: 'Supervisora Ficticia',
  firmadoPor: 'Gerente Ficticio',
  firmadoEn: '2026-12-30T16:10:00Z',
};
const USADO = {
  ...FIRMADO,
  id: 'salto-2',
  estado: 'usado',
  usadoEn: '2026-12-30T16:20:00Z',
  operador: 'Operador de prueba',
};
const SUSTITUIDO = { ...PENDIENTE, id: 'salto-3', estado: 'sustituido' };
const SOLICITUD = {
  tipo: 'requiere-autorizacion',
  solicitudId: 'sol-1',
  accion: 'syn.salto_folios.firmar',
  motivoRequerido: false,
  descripcion: 'Salto de folios de la restauración',
  detalles: [{ etiqueta: 'venta', valor: 'del 1001 al 1020' }],
  valorSolicitado: 25,
  unidad: 'cantidad',
  limiteUsuario: 0,
};
const R428 = { status: 428, statusText: 'Precondition Required' };
const EXITO = 'Salto de folios firmado. Falta volver a correr el comando.';

async function montar(elementos: object[] | null = [PENDIENTE], permisos = [PERMISO]) {
  // `core002` enciende el interceptor del 428, como en la aplicación real.
  const ctl = configurar([], { banderas: { core002: true } }, [
    {
      provide: PRESENTADOR_DE_AUTORIZACION,
      useFactory: () => crearPresentador(TestBed.inject(Injector)),
    },
  ]);
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(SaltosDeFoliosPantalla);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  if (elementos && permisos.includes(PERMISO)) ctl.expectOne(LISTA).flush({ elementos });
  await asentar(f);
  const notificar = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
  const el = f.nativeElement as HTMLElement;
  return { ctl, f, el, notificar };
}

type Montada = Awaited<ReturnType<typeof montar>>;

const estadoDe = (el: HTMLElement, id = 'salto-1') =>
  el.querySelector(`[data-salto="${id}"] [data-estado]`)?.textContent?.trim();
const aviso = (el: HTMLElement) =>
  el.querySelector('[data-aviso-salto]')?.textContent?.replace(/\s+/g, ' ').trim();
const campo = (el: HTMLElement) => el.querySelector('[data-motivo]') as HTMLTextAreaElement;
const solicitar = (el: HTMLElement) => el.querySelector('[data-solicitar]') as HTMLButtonElement;

/** Escribe el motivo, pulsa «Solicitar firma» y responde 428; devuelve el diálogo ya abierto. */
async function pedirFirma(m: Montada) {
  escribir(campo(m.el), '  Restauración de prueba  ');
  solicitar(m.el).click();
  const primera = await esperarPeticion(m.ctl, FIRMA);
  primera.flush(SOLICITUD, R428);
  for (let i = 0; i < 200 && !document.querySelector('.ui-dialogo'); i++)
    await new Promise<void>((r) => setTimeout(r, 5));
  await asentar(m.f);
  return { primera, d: document.querySelector('.ui-dialogo') as HTMLElement };
}

async function responder(m: Montada, elementos: object[]) {
  (await esperarPeticion(m.ctl, LISTA)).flush({ elementos });
  await asentar(m.f);
}

describe('Saltos de folios (IT-1324; SPEC-SYN-002 §8.9)', () => {
  afterEach(() => {
    limpiar();
    document
      .querySelectorAll('app-saltos-de-folios, body > div[id^="root"]')
      .forEach((e) => e.remove());
    vi.restoreAllMocks();
  });

  it('AC-15: sin syn.salto_folios.solicitar no consulta nada y lo dice', async () => {
    const { el, ctl } = await montar(null, [{ permiso: 'syn.salto_folios.firmar', limite: null }]);
    ctl.expectNone(LISTA);
    expect(el.textContent).toContain('No tiene permiso para ver los saltos de folios');
    expect(el.querySelector('[data-actualizar]')).toBeNull();
    expect(aviso(el)).toBeUndefined();
  });

  it('lista los saltos con el detalle por serie; axe sin violaciones', async () => {
    const { el } = await montar([PENDIENTE]);
    expect(estadoDe(el)).toBe('Falta la firma');
    expect([...el.querySelectorAll('[data-serie]')].map((x) => x.textContent?.trim())).toEqual([
      'venta: del 1001 al 1020 (20 folios)',
      'cotizacion: del 51 al 55 (5 folios)',
    ]);
    expect(el.querySelector('[data-total]')?.textContent).toContain('25');
    expect(campoPorEtiqueta(document, 'Motivo del salto')).toBe(campo(el));
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('cargando, vacío y error del servidor con Actualizar', async () => {
    const m = await montar(null);
    expect(m.el.textContent).toContain('Cargando saltos de folios');
    m.ctl.expectOne(LISTA).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    (m.el.querySelector('[data-actualizar]') as HTMLButtonElement).click();
    await responder(m, []);
    expect(m.el.querySelector('[data-error]')).toBeNull();
    expect(m.el.textContent).toContain('No hay saltos de folios');
    expect(aviso(m.el)).toBeUndefined();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  for (const [nombre, salto] of [
    ['pendiente', PENDIENTE],
    ['firmado', FIRMADO],
  ] as const)
    it(`AC-17: con una propuesta ${nombre} el aviso está arriba y no se puede cerrar`, async () => {
      const { el } = await montar([USADO, salto]);
      expect(aviso(el)).toBe(AVISO);
      const caja = el.querySelector('[data-aviso-salto]') as HTMLElement;
      expect(caja.querySelector('button')).toBeNull();
      expect(
        caja.compareDocumentPosition(el.querySelector('.saltos') as Node) &
          Node.DOCUMENT_POSITION_FOLLOWING,
      ).toBeTruthy();
    });

  it('AC-17: solo con usado y sustituido no hay aviso; dicen lo que pasó', async () => {
    const { el } = await montar([USADO, SUSTITUIDO]);
    expect(aviso(el)).toBeUndefined();
    expect(estadoDe(el, 'salto-2')).toBe('Aplicado');
    expect(el.querySelector('[data-aplicado]')?.textContent).toContain('Operador de prueba');
    expect(estadoDe(el, 'salto-3')).toBe('Sustituido');
    expect(el.querySelector('[data-motivo]')).toBeNull();
    expect(el.querySelector('[data-solicitar]')).toBeNull();
  });

  it('sin motivo no se envía nada; el error va en el campo y el foco regresa a él', async () => {
    const m = await montar();
    escribir(campo(m.el), '   ');
    solicitar(m.el).click();
    await asentar(m.f);
    m.ctl.expectNone(FIRMA);
    expect(m.el.querySelector('[data-falta-motivo]')?.textContent).toContain('Escriba el motivo');
    expect(campo(m.el).getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement).toBe(campo(m.el));
    expect(campo(m.el).maxLength).toBe(300);
  });

  it('AC-16: al firmar en el diálogo la fila pasa a «Firmado; falta aplicar» con quién y cuándo', async () => {
    const m = await montar();
    const { primera, d } = await pedirFirma(m);
    expect(primera.request.method).toBe('POST');
    expect(primera.request.body).toEqual({ motivo: 'Restauración de prueba' });
    expect(d.querySelector('[data-accion]')?.textContent).toContain(
      'Salto de folios de la restauración',
    );
    escribir(campoPorEtiqueta(d, 'Acceso del autorizador'), 'gerente');
    escribir(campoPorEtiqueta(d, 'Contraseña del autorizador'), 'secreta-de-prueba');
    boton(d, 'Autorizar')!.click();
    (await esperarPeticion(m.ctl, APROBAR)).flush({ id: 'sol-1', estado: 'aprobada' });
    const segunda = await esperarPeticion(m.ctl, FIRMA);
    expect(segunda.request.body).toEqual({
      motivo: 'Restauración de prueba',
      autorizacionId: 'sol-1',
    });
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(
      primera.request.headers.get('Idempotency-Key'),
    );
    segunda.flush(FIRMADO);
    await responder(m, [FIRMADO]);
    expect(estadoDe(m.el)).toBe('Firmado; falta aplicar');
    const firma = m.el.querySelector('[data-firma]')?.textContent ?? '';
    expect(firma).toContain('Gerente Ficticio');
    expect(firma).toContain(formatearFechaHora('2026-12-30T16:10:00Z'));
    expect(m.el.querySelector('[data-falta-comando]')?.textContent).toContain(
      'Falta volver a correr',
    );
    expect(aviso(m.el)).toBe(AVISO);
    expect(m.notificar).toHaveBeenCalledWith(EXITO);
    expect(document.activeElement).toBe(m.el.querySelector('[data-salto="salto-1"]'));
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('AC-16: si se deja pendiente sigue «Falta la firma», sin éxito, y se puede volver a pedir', async () => {
    const m = await montar();
    const { primera, d } = await pedirFirma(m);
    boton(d, 'Esperar a otra persona')!.click();
    await asentar(m.f);
    expect(estadoDe(m.el)).toBe('Falta la firma');
    expect(m.el.querySelector('[data-error]')).toBeNull();
    expect(campo(m.el).value).toBe('  Restauración de prueba  ');
    expect(m.notificar).not.toHaveBeenCalledWith(EXITO);
    m.ctl.expectNone(FIRMA);
    solicitar(m.el).click();
    const otra = await esperarPeticion(m.ctl, FIRMA);
    expect(otra.request.headers.get('Idempotency-Key')).not.toBe(
      primera.request.headers.get('Idempotency-Key'),
    );
    otra.flush(FIRMADO);
    await responder(m, [FIRMADO]);
    expect(estadoDe(m.el)).toBe('Firmado; falta aplicar');
  });

  it('AC-16: un 409 recarga la lista una vez y no se anuncia como éxito', async () => {
    const m = await montar();
    escribir(campo(m.el), 'Restauración de prueba');
    solicitar(m.el).click();
    (await esperarPeticion(m.ctl, FIRMA)).flush(
      { codigo: 'syn.salto_folios.transicion_invalida' },
      { status: 409, statusText: 'x' },
    );
    await responder(m, [SUSTITUIDO]);
    expect(m.el.querySelector('[data-conflicto]')?.textContent).toContain(
      'ya no está pendiente de firma',
    );
    expect(m.notificar).not.toHaveBeenCalled();
    expect(aviso(m.el)).toBeUndefined();
    m.ctl.expectNone(FIRMA);
  });

  it('un 403 o un 422 se muestran en su lugar y la propuesta sigue sin firma', async () => {
    const m = await montar();
    escribir(campo(m.el), 'Restauración de prueba');
    solicitar(m.el).click();
    (await esperarPeticion(m.ctl, FIRMA)).flush(
      { codigo: 'core.permiso.denegado' },
      { status: 403, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(estadoDe(m.el)).toBe('Falta la firma');
    expect(m.notificar).not.toHaveBeenCalledWith(EXITO);
    m.ctl.expectNone(LISTA);
  });

  it('respuesta perdida: el envío queda congelado y se repite igual, con la misma clave', async () => {
    const m = await montar();
    escribir(campo(m.el), 'Restauración de prueba');
    solicitar(m.el).click();
    const primera = await esperarPeticion(m.ctl, FIRMA);
    primera.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(campo(m.el).readOnly).toBe(true);
    expect(solicitar(m.el).textContent?.trim()).toBe('Reintentar el envío');
    solicitar(m.el).click();
    const segunda = await esperarPeticion(m.ctl, FIRMA);
    expect(segunda.request.body).toEqual({ motivo: 'Restauración de prueba' });
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(
      primera.request.headers.get('Idempotency-Key'),
    );
    segunda.flush(FIRMADO);
    await responder(m, [FIRMADO]);
    expect(m.el.querySelector('[data-por-confirmar]')).toBeNull();
    expect(estadoDe(m.el)).toBe('Firmado; falta aplicar');
  });

  it('respuesta perdida de algo que sí se guardó: al actualizar se ve firmado y se suelta el envío', async () => {
    const m = await montar();
    escribir(campo(m.el), 'Restauración de prueba');
    solicitar(m.el).click();
    (await esperarPeticion(m.ctl, FIRMA)).error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    (m.el.querySelector('[data-actualizar]') as HTMLButtonElement).click();
    await responder(m, [FIRMADO]);
    expect(m.el.querySelector('[data-por-confirmar]')).toBeNull();
    expect(estadoDe(m.el)).toBe('Firmado; falta aplicar');
  });

  it('un solo envío en vuelo, aunque se pulse dos veces', async () => {
    const m = await montar();
    escribir(campo(m.el), 'Restauración de prueba');
    solicitar(m.el).click();
    solicitar(m.el).form!.dispatchEvent(new Event('submit', { cancelable: true }));
    await asentar(m.f);
    expect(m.ctl.match(FIRMA)).toHaveLength(1);
    expect(solicitar(m.el).disabled).toBe(true);
  });
});
