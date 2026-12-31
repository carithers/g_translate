// 只调整翻译页的样式，不移动或替换 Google 的控件。
((enabled) => {
    if (location.origin !== 'https://translate.google.com') return null;

    const id = 'quicktranslate-compact';
    document.querySelector('style#' + id)?.remove();
    if (!enabled || location.pathname !== '/') return false;

    const input = document.querySelector('textarea[role="combobox"]');
    const main = input?.closest('[role="main"]');
    const banner = document.querySelector('header#gb[role="banner"]');
    const modes = document.querySelector('nav button[aria-label="文本翻译"]');
    const output = main?.querySelector('[role="region"]');
    if (!main || !output || !banner || !modes || !main.querySelector('[role="tablist"]')) return false;

    const style = document.createElement('style');
    style.id = id;
    try {
        style.textContent = `
            body { overflow-y: auto !important; }
            /* 同时收起顶栏占位、模式切换容器和历史记录导航。 */
            header#gb[role="banner"],
            c-wiz[view] > div > div:empty:first-child:has(+ div textarea[role="combobox"]),
            div:has(> nav button[aria-label="文本翻译"]),
            nav:has([data-probe-id="translation_history_footer_button"]),
            nav:has([data-probe-id="saved_translations_footer_button"]),
            [role="main"] div:has(> [role="button"][aria-label="发送反馈"]:only-child),
            [role="main"] button:is([aria-label="保存翻译"], [aria-label="使用 Google 搜索"], [aria-label="语音翻译"],
                [aria-label="请对此翻译评分"], [aria-label="分享此译文"]) {
                display: none !important;
            }

            /* 在宽屏下让短文本的操作栏靠近底部，长文本仍可自然撑高页面。 */
            c-wiz:has(> div > nav button[aria-label="文本翻译"]) {
                padding: 0 8px 8px !important;
                min-height: auto !important;
            }
            /* 语言选择器沿用原版的搜索与滚动，补回隐藏顶栏后空出的高度。 */
            [role="main"] div:has(button[aria-label="关闭搜索"]) > [role="listbox"] {
                height: calc(100vh - 116px) !important;
            }
            [role="main"] c-wiz:has(> span > span > div > textarea[role="combobox"]) {
                min-height: clamp(132px, calc(100vh - 60px), 360px) !important;
            }
            @media (max-width: 719px) {
                [role="main"] c-wiz:has(> span > span > div > textarea[role="combobox"]) {
                    min-height: 96px !important;
                }
                [role="main"] div:has(> textarea[role="combobox"]), [role="main"] [role="region"] > div {
                    padding-top: 8px !important;
                }
                [role="main"] button:is([aria-label="听取原文"], [aria-label="听取译文"], [aria-label="复制译文"]) {
                    height: 32px !important;
                    padding-block: 4px !important;
                }
            }
        `;
        document.head.append(style);
        // DOM 或页面策略变化时，立即撤销不完整的调整。
        if (!style.sheet || banner.offsetHeight || modes.offsetHeight ||
            !input.clientWidth || !main.clientWidth || main.getBoundingClientRect().top > 40 ||
            input.getBoundingClientRect().top - main.getBoundingClientRect().top > 115) {
            style.remove();
            return false;
        }
        return true;
    } catch {
        style.remove();
        return false;
    }
})
