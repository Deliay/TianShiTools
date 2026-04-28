export function scrollTreeItemIntoView(id) {
    setTimeout(function() {
        var items = document.querySelectorAll('fluent-tree-item');
        for (var i = 0; i < items.length; i++) {
            var item = items[i];
            if (item.querySelector('[part="item"]') && item.querySelector('[part="item"]').getAttribute('data-treeitem-id') === id) {
                item.scrollIntoView({ behavior: 'smooth', block: 'center' });
                break;
            }
        }
    }, 100);
};