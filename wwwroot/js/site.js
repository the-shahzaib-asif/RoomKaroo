// Escapes text before it is placed into HTML built by jQuery or template strings.
function esc(value) {
    return $("<div>").text(value == null ? "" : String(value)).html();
}
