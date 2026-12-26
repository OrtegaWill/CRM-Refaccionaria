import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import {
  INV,
  MOTIVO_A,
  SALDO_A,
  atender428,
  configurarInv,
  elegirOpcion,
  responderAlmacenes,
  responderMotivos,
  solicitud428,
} from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Existencias } from './existencias';

const URL = `${INV}/saldos?pagina=1&tamano=50`;
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const MOV = {
  id: 'mv-1',
  creadoEn: '2026-12-01T10:00:00-06:00',
  tipo: 'entrada_compra',
  sentido: 1,
  cantidad: 5,
  costoUnitario: 11.5,
  existenciaResultante: 5,
  origen: { tipo: 'com.recepcion_linea', id: 'o-1', lineaId: 'l-1' },
  compensaAId: null,
  compensadoPorId: 'mv-2',
  usuario: { id: 'u-1', nombre: 'Usuaria de prueba' },
  autorizacionId: null,
};

async function montar(
  p = ['inv.existencia.consultar', 'inv.movimiento.registrar', 'cat.costo.consultar'],
  filas: object[] = [SALDO_A],
  con428 = false,
) {
  const ctl = configurarInv(con428);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Existencias);
  f.detectChanges();
  responderAlmacenes(ctl);
  if (p.includes('inv.existencia.consultar')) ctl.expectOne(URL).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Existencias y kardex (IT-030; SPEC-INV-001 §5.1, FR-005)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista existencia, reservado, disponible y en tránsito, con el nombre del almacén', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Concepto de prueba uno');
    expect(t).toContain('AL1 · Almacén de prueba uno');
    for (const c of ['Existencia', 'Reservado', 'Disponible', 'En tránsito'])
      expect(t).toContain(c);
  });

  it('criterio 3: sin cat.costo.consultar no aparece el costo, aunque llegara en la respuesta', async () => {
    const m = await montar(['inv.existencia.consultar']);
    expect(m.el.textContent).not.toContain('Costo promedio');
    expect(m.el.textContent).not.toContain('12.3456');
    expect(m.el.textContent).not.toContain('12,3456');
  });

  it('criterio 3: con cat.costo.consultar el costo promedio se ve con cuatro decimales', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Costo promedio');
    expect(m.el.textContent).toContain('12.3456');
  });

  it('D11: la columna «Costo promedio» no se corta: reserva 3 × --space-12 como mínimo', async () => {
    const m = await montar();
    const rejilla = m.el.querySelector(
      'ui-tabla [role="grid"], ui-tabla [style*="--plantilla"]',
    ) as HTMLElement;
    const estilo = rejilla.getAttribute('style') ?? '';
    const columnas = estilo.split('minmax(').slice(1);
    // Producto, Almacén, Disponible, Reservado, ..., Costo promedio, Acciones: la del costo es la anterior a «Acciones».
    expect(columnas.some((c) => c.startsWith('calc(var(--space-12) * 3), 1fr)'))).toBe(true);
  });

  it('criterio 2: ninguna existencia se edita; solo hay filtros y acciones que crean documentos', async () => {
    const m = await montar();
    const tabla = m.el.querySelector('ui-tabla') as HTMLElement;
    expect(tabla.querySelectorAll('input:not([type="checkbox"])').length).toBe(0);
    expect(tabla.querySelectorAll('[contenteditable="true"]').length).toBe(0);
  });

  it('una existencia negativa se señala', async () => {
    const m = await montar(undefined, [{ ...SALDO_A, existencia: -2, disponible: -5 }]);
    expect(m.el.textContent).toContain('Negativa');
  });

  it('filtros: la búsqueda, el almacén y «solo con existencia» van al servidor y vuelven a la página 1', async () => {
    const m = await montar();
    escribir(m.el.querySelector('ui-busqueda input'), 'filtro');
    await new Promise((r) => setTimeout(r, 400));
    await asentar(m.f);
    m.ctl.expectOne(`${URL}&q=filtro`).flush(pagina([]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Ningún producto coincide');
    (m.el.querySelector('[data-solo-con-existencia]') as HTMLInputElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${URL}&q=filtro&soloConExistencia=true`).flush(pagina([SALDO_A]));
  });

  it('kardex: pide conceptoId y almacenId, muestra la compensación y el costo solo con permiso', async () => {
    const m = await montar();
    boton(m.el, 'Kardex de Concepto de prueba uno')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/movimientos?pagina=1&tamano=50&conceptoId=c-1&almacenId=al-1`)
      .flush(pagina([MOV]));
    await asentar(m.f);
    const t = panel().textContent ?? '';
    expect(t).toContain('Entrada por compra');
    expect(t).toContain('Compensado');
    expect(t).toContain('Usuaria de prueba');
    expect(t).toContain('Costo unitario');
    expect(t).toContain('11.5000');
  });

  it('criterio 3: el kardex sin cat.costo.consultar no muestra el costo unitario', async () => {
    const m = await montar(['inv.existencia.consultar']);
    boton(m.el, 'Kardex de Concepto de prueba uno')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/movimientos?pagina=1&tamano=50&conceptoId=c-1&almacenId=al-1`)
      .flush(pagina([MOV]));
    await asentar(m.f);
    expect(panel().textContent).not.toContain('Costo unitario');
    expect(panel().textContent).not.toContain('11.5000');
  });

  it('kardex: una fecha inválida no se envía; una válida y «más recientes primero» sí', async () => {
    const m = await montar();
    boton(m.el, 'Kardex de Concepto de prueba uno')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/movimientos?pagina=1&tamano=50&conceptoId=c-1&almacenId=al-1`)
      .flush(pagina([]));
    await asentar(m.f);
    expect(panel().textContent).toContain('todavía no tiene movimientos');
    escribir(campoPorEtiqueta(panel(), 'Desde'), '2026-13-40');
    boton(panel(), 'Aplicar')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Escribe una fecha');
    m.ctl.expectNone((r) => r.url === `${INV}/movimientos`);
    escribir(campoPorEtiqueta(panel(), 'Desde'), '2026-12-01');
    (panel().querySelector('[data-reciente-primero]') as HTMLInputElement).click();
    boton(panel(), 'Aplicar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === `${INV}/movimientos`);
    expect(q.request.params.get('desde')).toMatch(/^2026-12-01T/);
    expect(q.request.params.get('orden')).toBe('-creadoEn');
    q.flush(pagina([]));
  });

  it('movimiento manual: cuerpo exacto con motivo e Idempotency-Key; no manda existencia ni costo', async () => {
    const m = await montar();
    boton(m.el, 'Registrar movimiento de Concepto de prueba uno')?.click();
    await asentar(m.f);
    responderMotivos(m.ctl);
    await asentar(m.f);
    boton(panel(), 'Registrar movimiento')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('mayor que cero');
    expect(panel().textContent).toContain('Elige un motivo');
    m.ctl.expectNone(`${INV}/movimientos`);
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '2');
    const sel = panel()
      .querySelectorAll('ui-selector')[1]
      .querySelector('[role="combobox"]') as HTMLElement;
    sel.click();
    await asentar(m.f);
    (capa().querySelector('[role="option"]') as HTMLElement).click();
    await asentar(m.f);
    boton(panel(), 'Registrar movimiento')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/movimientos`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      tipo: 'salida_merma',
      conceptoId: 'c-1',
      almacenId: 'al-1',
      cantidad: 2,
      motivoId: MOTIVO_A.id,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'BR-INV-006', disponible: 7 }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    // Con el negativo apagado no se ofrece autorización (AC-INV-06): solo el error y el disponible.
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'no permite existencia negativa',
    );
    expect(panel().querySelector('[data-disponible-error]')?.textContent).toContain('7');
    expect(panel().textContent).not.toContain('autoriz');
  });

  it('revisión 1: la cantidad del movimiento con coma no se acepta y se pide el punto decimal', async () => {
    const m = await montar();
    boton(m.el, 'Registrar movimiento de Concepto de prueba uno')?.click();
    await asentar(m.f);
    responderMotivos(m.ctl);
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), panel(), 'Motivo', 'Motivo de prueba uno');
    for (const mala of ['1,5', '1,500']) {
      escribir(campoPorEtiqueta(panel(), 'Cantidad'), mala);
      boton(panel(), 'Registrar movimiento')?.click();
      await asentar(m.f);
      expect(panel().textContent).toContain('punto decimal y sin separador de miles');
    }
    m.ctl.expectNone(`${INV}/movimientos`);
  });

  it('movimiento manual: tras un corte de red el reintento usa la misma clave de idempotencia', async () => {
    const m = await montar();
    boton(m.el, 'Registrar movimiento de Concepto de prueba uno')?.click();
    await asentar(m.f);
    responderMotivos(m.ctl);
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '1');
    (
      panel().querySelectorAll('ui-selector')[1].querySelector('[role="combobox"]') as HTMLElement
    ).click();
    await asentar(m.f);
    (capa().querySelector('[role="option"]') as HTMLElement).click();
    await asentar(m.f);
    boton(panel(), 'Registrar movimiento')?.click();
    await asentar(m.f);
    const q1 = m.ctl.expectOne(`${INV}/movimientos`);
    const k1 = q1.request.headers.get('Idempotency-Key');
    q1.error(new ProgressEvent('error'));
    await asentar(m.f);
    // Sin respuesta: queda por confirmar, no se puede registrar otro y lo único que sale es lo mismo.
    expect(panel().querySelector('[data-por-confirmar]')?.textContent).toContain(
      'No sabemos si se guardó',
    );
    expect(boton(panel(), 'Registrar movimiento')?.disabled).toBe(true);
    boton(panel(), 'Reintentar')?.click();
    await asentar(m.f);
    const q2 = m.ctl.expectOne(`${INV}/movimientos`);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(k1);
    expect(q2.request.body).toEqual(q1.request.body);
    q2.error(new ProgressEvent('error')); // vuelve a perderse
    await asentar(m.f);
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    boton(panel(), 'Reintentar')?.click();
    await asentar(m.f);
    const q3 = m.ctl.expectOne(`${INV}/movimientos`);
    expect(q3.request.headers.get('Idempotency-Key')).toBe(k1);
    q3.flush({ id: 'mv-1' }); // el servidor devuelve lo guardado
    await asentar(m.f);
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });

  it('DEC-129 punto 9: una entrada de ajuste lleva su costo unitario; sin cat.costo.consultar no se ofrece', async () => {
    const m = await montar();
    boton(m.el, 'Registrar movimiento de Concepto de prueba uno')?.click();
    await asentar(m.f);
    responderMotivos(m.ctl);
    await asentar(m.f);
    const esperar = () => asentar(m.f);
    await elegirOpcion(esperar, panel(), 'Tipo de movimiento', 'Ajuste de entrada');
    await elegirOpcion(esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '3');
    boton(panel(), 'Registrar movimiento')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Escribe el costo unitario');
    m.ctl.expectNone(`${INV}/movimientos`);
    escribir(campoPorEtiqueta(panel(), 'Costo unitario'), '4.5');
    boton(panel(), 'Registrar movimiento')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/movimientos`).request.body).toEqual({
      tipo: 'entrada_ajuste',
      conceptoId: 'c-1',
      almacenId: 'al-1',
      cantidad: 3,
      costoUnitario: 4.5,
      motivoId: MOTIVO_A.id,
    });
    limpiar();
    TestBed.resetTestingModule();
    const s = await montar(['inv.existencia.consultar', 'inv.movimiento.registrar']);
    boton(s.el, 'Registrar movimiento de Concepto de prueba uno')?.click();
    await asentar(s.f);
    responderMotivos(s.ctl);
    await asentar(s.f);
    (
      panel().querySelectorAll('ui-selector')[0].querySelector('[role="combobox"]') as HTMLElement
    ).click();
    await asentar(s.f);
    const opciones = Array.from(capa().querySelectorAll('[role="option"]')).map((o) =>
      o.textContent?.trim(),
    );
    expect(opciones).toEqual(['Ajuste de salida', 'Merma']);
  });

  it('DEC-129 punto 9 y CP-INV 428: una salida sin límite para autorizar abre la autorización y reenvía con autorizacionId y la MISMA clave', async () => {
    const m = await montar(undefined, [SALDO_A], true);
    boton(m.el, 'Registrar movimiento de Concepto de prueba uno')?.click();
    await asentar(m.f);
    responderMotivos(m.ctl);
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), panel(), 'Motivo', 'Motivo de prueba uno');
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '2');
    boton(panel(), 'Registrar movimiento')?.click();
    await asentar(m.f);
    const r = await atender428(
      m.ctl,
      `${INV}/movimientos`,
      solicitud428('inv.ajuste.autorizar', 2),
    );
    expect(r.reenvio.request.body).toEqual({
      ...(r.cuerpoOriginal as object),
      autorizacionId: 'sol-1',
    });
    expect(r.reenvio.request.headers.get('Idempotency-Key')).toBe(r.clave);
    r.reenvio.flush({ id: 'mv-9' });
    await asentar(m.f);
    expect(panel()).toBeNull();
    m.ctl.expectOne(URL).flush(pagina([SALDO_A]));
  });

  it('sin motivos configurados la pantalla lo dice y no deja registrar', async () => {
    const m = await montar();
    boton(m.el, 'Registrar movimiento de Concepto de prueba uno')?.click();
    await asentar(m.f);
    responderMotivos(m.ctl, []);
    await asentar(m.f);
    expect(panel().querySelector('[data-sin-motivos]')?.textContent).toContain(
      'Todavía no hay motivos',
    );
    expect(boton(panel(), 'Registrar movimiento')?.disabled).toBe(true);
  });

  it('sin inv.movimiento.registrar no se ofrece registrar movimientos', async () => {
    const m = await montar(['inv.existencia.consultar']);
    expect(boton(m.el, 'Registrar movimiento')).toBeNull();
  });

  it('sin inv.existencia.consultar no se pide nada', async () => {
    const m = await montar([]);
    expect(m.el.textContent).toContain('No tienes permiso');
    m.ctl.expectNone((r) => r.url.startsWith(`${INV}/saldos`));
  });

  it('un error al listar se dice como error, no como lista vacía', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('inv.existencia.consultar'));
    const f = TestBed.createComponent(Existencias);
    f.detectChanges();
    responderAlmacenes(ctl);
    ctl.expectOne(URL).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.textContent).not.toContain('Todavía no hay');
  });

  it('axe, con el kardex y el formulario abiertos', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Kardex de Concepto de prueba uno')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/movimientos?pagina=1&tamano=50&conceptoId=c-1&almacenId=al-1`)
      .flush(pagina([MOV]));
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
