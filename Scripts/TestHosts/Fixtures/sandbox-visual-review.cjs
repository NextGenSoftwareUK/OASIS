'use strict';

const fs = require('node:fs/promises');
const path = require('node:path');

async function captureAndAudit(page, screen, directory, failures) {
  const png = await page.screenshot({ path: path.join(directory, screen + '.png'), fullPage: true,
    animations: 'disabled', caret: 'hide' });
  const baseline = path.join(process.env.UI_BASELINES, screen + '.png');
  try {
    if (!png.equals(await fs.readFile(baseline))) failures.push(screen + ': screenshot differs from approved baseline');
  } catch (error) {
    if (error.code !== 'ENOENT') throw error;
    failures.push(screen + ': approved baseline is missing');
  }

  const runtime = process.env.PLAYWRIGHT_RUNTIME || process.env.OASIS_PROFILE_BROWSER_RUNTIME;
  await page.addScriptTag({ path: require.resolve('axe-core/axe.min.js', { paths: [runtime] }) });
  const findings = await page.evaluate(async (phone) => {
    const issues = [];
    const root = document.documentElement;
    if (Math.max(root.scrollWidth, document.body.scrollWidth) > root.clientWidth + 1)
      issues.push('Horizontal page overflow');

    const label = el => el.id ? '#' + el.id : el.tagName.toLowerCase() + (el.classList[0] ? '.' + el.classList[0] : '');
    const visible = el => el.getClientRects().length && el.getBoundingClientRect().width > 0 &&
      el.getBoundingClientRect().height > 0 && getComputedStyle(el).visibility === 'visible';
    const controls = [...document.querySelectorAll('button, input:not([type=hidden]), textarea, select, a[href], summary, [role=button], [role=tab]')].filter(visible);
    const boxes = controls.map(el => ({ el, box: el.getBoundingClientRect() }));
    for (const { el, box } of boxes) {
      if (box.width < 44 || box.height < 44) issues.push(label(el) + ': touch target below 44 px');
      if (box.left < -1 || box.right > root.clientWidth + 1) issues.push(label(el) + ': control is cut off horizontally');
    }
    for (let i = 0; i < boxes.length; i++) {
      const { el, box } = boxes[i];
      for (const next of boxes.slice(i + 1)) {
        if (el.contains(next.el) || next.el.contains(el)) continue;
        const b = next.box;
        const x = Math.max(0, box.left - b.right, b.left - box.right);
        const y = Math.max(0, box.top - b.bottom, b.top - box.bottom);
        if (Math.hypot(x, y) < 7.99) issues.push(label(el) + ' and ' + label(next.el) + ': control spacing below 8 px');
      }
    }
    for (const el of [...document.querySelectorAll('button, input:not([type=hidden]), textarea, select, .card')].filter(visible)) {
      const style = getComputedStyle(el);
      if (['paddingTop', 'paddingRight', 'paddingBottom', 'paddingLeft'].some(key => parseFloat(style[key]) < 12))
        issues.push(label(el) + ': padding below 12 px');
    }

    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    const textBoxes = [];
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      const el = node.parentElement;
      if (!node.textContent.trim() || !el || el.closest('script, style, noscript') || !visible(el)) continue;
      const range = document.createRange();
      range.selectNodeContents(node);
      const rects = [...range.getClientRects()].filter(rect => rect.width > 0 && rect.height > 0);
      if (!rects.length) continue;
      const style = getComputedStyle(el);
      const font = parseFloat(style.fontSize);
      const line = parseFloat(style.lineHeight);
      if (!Number.isFinite(line) || line / font < 1.399) issues.push(label(el) + ': text line height below 1.4 or unspecified');
      if (phone && font < 16 && !el.closest('button, input, label, h1, h2, h3, h4, h5, h6, [role=tab]'))
        issues.push(label(el) + ': phone body text below 16 px');
      for (const rect of rects) {
        for (let clip = el; clip && clip !== document.body; clip = clip.parentElement) {
          const clipStyle = getComputedStyle(clip);
          const b = clip.getBoundingClientRect();
          if ((['hidden', 'clip'].includes(clipStyle.overflowX) && (rect.left < b.left - 1 || rect.right > b.right + 1)) ||
              (['hidden', 'clip'].includes(clipStyle.overflowY) && (rect.top < b.top - 1 || rect.bottom > b.bottom + 1))) {
            issues.push(label(el) + ': text clipped by ' + label(clip));
            break;
          }
        }
        textBoxes.push({ el, rect });
      }
    }
    textBoxes.sort((a, b) => a.rect.top - b.rect.top);
    for (let i = 0; i < textBoxes.length; i++) {
      const { el, rect } = textBoxes[i];
      for (let j = i + 1; j < textBoxes.length && textBoxes[j].rect.top < rect.bottom - 1; j++) {
        const other = textBoxes[j];
        if (el === other.el || el.contains(other.el) || other.el.contains(el)) continue;
        const b = other.rect;
        if (Math.min(rect.right, b.right) - Math.max(rect.left, b.left) > 1 &&
            Math.min(rect.bottom, b.bottom) - Math.max(rect.top, b.top) > 1)
          issues.push(label(el) + ' and ' + label(other.el) + ': overlapping text');
      }
    }
    const axe = await globalThis.axe.run();
    for (const rule of axe.violations)
      issues.push('axe ' + rule.id + ': ' + rule.nodes.map(node => node.target.join(' ')).join(', '));
    return [...new Set(issues)];
  }, (process.env.UI_SIZE || process.env.OASIS_SANDBOX_UI_SIZE) === 'pixel7');
  failures.push(...findings.map(issue => screen + ': ' + issue));
  await fs.appendFile(path.join(directory, 'visual-findings.txt'), failures.length ?
    screen + '\n' + failures.filter(issue => issue.startsWith(screen + ':')).join('\n') + '\n' : '');
}

module.exports = { captureAndAudit };
