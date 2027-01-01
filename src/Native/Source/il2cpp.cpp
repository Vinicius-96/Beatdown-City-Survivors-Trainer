#include "il2cpp.h"

#include <algorithm>
#include <array>
#include <charconv>
#include <cmath>
#include <cstring>
#include <limits>
#include <vector>

namespace trainer {
namespace {

// Layout of the runtime objects, confirmed in Unity 6000.4 (metadata 39, x64); check it again in each new game.
constexpr std::uint64_t kAssemblyImage = 0x00;
constexpr std::uint64_t kImageName = 0x00, kImageClassCount = 0x18, kImageMetadata = 0x28;
constexpr std::uint64_t kMetadataFirstClass = 0x00, kMetadataImage = 0x10;
constexpr std::uint64_t kClassFields = 0x80, kClassStatics = 0xB8, kClassInstanceSize = 0xF8, kClassFieldCount = 0x124;
constexpr std::uint64_t kObjectHeader = 0x10;
constexpr std::uint64_t kArrayLength = 0x18, kArrayItems = 0x20;
constexpr std::uint16_t kFieldStatic = 0x10, kFieldLiteral = 0x40;

struct ClassHead {
    std::uint64_t image, collector, name, name_space, own_type[2], reference_type[2], element, cast, declaring, parent;
};
struct FieldInfo { std::uint64_t name, type, owner; std::int32_t offset; std::uint32_t token; };
struct TypeInfo { std::uint64_t data; std::uint16_t attributes; std::uint8_t kind, flags; std::uint32_t pad; };
static_assert(offsetof(ClassHead, name) == 0x10 && offsetof(ClassHead, own_type) == 0x20 && offsetof(ClassHead, element) == 0x40 &&
              offsetof(ClassHead, declaring) == 0x50 && offsetof(ClassHead, parent) == 0x58);
static_assert(sizeof(FieldInfo) == 32 && sizeof(TypeInfo) == 16);

constexpr std::size_t kLongestName = 128;
constexpr int kDeepestClass = 32;
constexpr std::uint16_t kMostFields = 4096;
constexpr std::uint32_t kMostClasses = 1u << 20, kMostAssemblies = 4096, kMostItems = 1u << 16;
constexpr auto kSearchAgain = std::chrono::seconds(1); // looking through every class takes milliseconds

std::optional<std::string> text_at(const Process& process, std::uint64_t address) {
    std::array<char, kLongestName> buffer{};
    // A name may end right before memory that cannot be read, so no read crosses a page.
    for (std::size_t length = 0; length < buffer.size();) {
        const auto count = std::min<std::size_t>(buffer.size() - length, 0x1000 - (address + length) % 0x1000);
        if (!process.read(address + length, std::as_writable_bytes(std::span(buffer).subspan(length, count)))) return std::nullopt;
        if (std::memchr(buffer.data() + length, 0, count)) return std::string(buffer.data());
        length += count;
    }
    return std::nullopt;
}

template <std::size_t N>
std::optional<std::array<std::uint8_t, N>> code_at(const Process& process, std::uint64_t address) {
    return process.read<std::array<std::uint8_t, N>>(address);
}

// Address in the last four bytes of the instruction that ends at `end`.
template <std::size_t N>
std::uint64_t target(const std::array<std::uint8_t, N>& code, std::uint64_t start, std::size_t end) {
    std::int32_t distance;
    std::memcpy(&distance, code.data() + end - 4, sizeof distance);
    return start + end + static_cast<std::int64_t>(distance);
}

template <std::size_t N>
bool matches(const std::array<std::uint8_t, N>& code, std::size_t at, std::initializer_list<int> pattern) {
    if (at + pattern.size() > N) return false;
    for (const int byte : pattern) if (const auto found = code[at++]; byte >= 0 && found != byte) return false;
    return true;
}

// Position of the only match; nullopt if there is none or more than one.
template <std::size_t N>
std::optional<std::size_t> only_match(const std::array<std::uint8_t, N>& code, std::initializer_list<int> pattern) {
    std::optional<std::size_t> found;
    for (std::size_t i = 0; i < N; ++i) {
        if (!matches(code, i, pattern)) continue;
        if (found) return std::nullopt;
        found = i;
    }
    return found;
}

struct Module {
    std::uint64_t base = 0;
    ImageIdentity identity;
    IMAGE_DATA_DIRECTORY exports{};
};

std::optional<Module> module_at(const Process& process, std::uint64_t base) {
    const auto dos = process.read<IMAGE_DOS_HEADER>(base);
    if (!dos || dos->e_magic != IMAGE_DOS_SIGNATURE || dos->e_lfanew <= 0) return std::nullopt;
    const auto nt = process.read<IMAGE_NT_HEADERS64>(base + static_cast<std::uint32_t>(dos->e_lfanew));
    if (!nt || nt->Signature != IMAGE_NT_SIGNATURE || nt->FileHeader.Machine != IMAGE_FILE_MACHINE_AMD64) return std::nullopt;
    return Module{base, {nt->FileHeader.TimeDateStamp, nt->OptionalHeader.SizeOfImage}, nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_EXPORT]};
}

std::optional<std::uint64_t> exported(const Process& process, const Module& module, std::string_view name) {
    const auto table = process.read<IMAGE_EXPORT_DIRECTORY>(module.exports.VirtualAddress ? module.base + module.exports.VirtualAddress : 0);
    if (!table || table->NumberOfNames > kMostItems) return std::nullopt;
    // The names are sorted, as Windows itself needs them to be.
    for (std::uint32_t low = 0, high = table->NumberOfNames; low < high;) {
        const auto middle = low + (high - low) / 2;
        const auto label = process.read<std::uint32_t>(module.base + table->AddressOfNames + 4ull * middle);
        const auto found = label ? text_at(process, module.base + *label) : std::nullopt;
        if (!found) return std::nullopt;
        if (*found < name) { low = middle + 1; continue; }
        if (*found > name) { high = middle; continue; }
        const auto ordinal = process.read<std::uint16_t>(module.base + table->AddressOfNameOrdinals + 2ull * middle);
        if (!ordinal || *ordinal >= table->NumberOfFunctions) return std::nullopt;
        const auto function = process.read<std::uint32_t>(module.base + table->AddressOfFunctions + 4ull * *ordinal);
        return function ? std::optional(module.base + *function) : std::nullopt;
    }
    return std::nullopt;
}

struct Range { std::uint64_t begin, end; };

// mov rax,[end]; sub rax,[begin]; sar rax,3 - how the engine counts its assemblies.
std::optional<Range> assemblies(const Process& process, std::uint64_t function) {
    const auto code = code_at<18>(process, function);
    if (!code || !matches(*code, 0, {0x48, 0x8B, 0x05, -1, -1, -1, -1, 0x48, 0x2B, 0x05, -1, -1, -1, -1, 0x48, 0xC1, 0xF8, 0x03})) return std::nullopt;
    const auto end = process.read<std::uint64_t>(target(*code, function, 7));
    const auto begin = process.read<std::uint64_t>(target(*code, function, 14));
    if (!begin || !end || *begin == 0 || *end <= *begin || (*end - *begin) / 8 > kMostAssemblies) return std::nullopt;
    return Range{*begin, *end};
}

// il2cpp_image_get_class jumps to a function that turns the position into an index and ends jumping to
// another one, which starts looking the class up: mov rax,[table]; lea rsi,[rax+rdi*8].
std::optional<std::uint64_t> class_table(const Process& process, std::uint64_t function) {
    const auto jump = code_at<5>(process, function);
    if (!jump || !matches(*jump, 0, {0xE9})) return std::nullopt;
    const auto indexing = target(*jump, function, 5);
    const auto code = code_at<0x60>(process, indexing);
    if (!code) return std::nullopt;
    std::optional<std::uint64_t> lookup;
    for (std::size_t i = 0; i < code->size(); ++i) {
        if (!matches(*code, i, {0x48, 0x83, 0xC4, 0x28, 0xE9, -1, -1, -1, -1})) continue;
        const auto found = target(*code, indexing, i + 9);
        if (lookup && *lookup != found) return std::nullopt;
        lookup = found;
    }
    if (!lookup) return std::nullopt;
    const auto body = code_at<0x40>(process, *lookup);
    const auto at = body ? only_match(*body, {0x48, 0x8B, 0x05, -1, -1, -1, -1, 0x48, 0x8D, 0x34, 0xF8}) : std::nullopt;
    if (!at) return std::nullopt;
    const auto table = process.read<std::uint64_t>(target(*body, *lookup, *at + 7));
    return table && *table ? table : std::nullopt;
}

} // namespace

std::optional<Il2Cpp> Il2Cpp::attach(const Process& process, std::uint64_t base) {
    const auto module = module_at(process, base);
    if (!module) return std::nullopt;
    const auto list = exported(process, *module, "il2cpp_domain_get_assemblies");
    const auto lookup = exported(process, *module, "il2cpp_image_get_class");
    if (!list || !lookup) return std::nullopt;
    const auto range = assemblies(process, *list);
    const auto table = class_table(process, *lookup);
    if (!range || !table) return std::nullopt;

    for (auto slot = range->begin; slot < range->end; slot += 8) {
        const auto assembly = process.read<std::uint64_t>(slot);
        const auto image = assembly ? process.read<std::uint64_t>(*assembly + kAssemblyImage) : std::nullopt;
        const auto name = image ? process.read<std::uint64_t>(*image + kImageName) : std::nullopt;
        if (!name || text_at(process, *name) != kGameCode) continue;
        const auto count = process.read<std::uint32_t>(*image + kImageClassCount);
        const auto metadata = process.read<std::uint64_t>(*image + kImageMetadata);
        const auto first = metadata ? process.read<std::uint32_t>(*metadata + kMetadataFirstClass) : std::nullopt;
        const auto owner = metadata ? process.read<std::uint64_t>(*metadata + kMetadataImage) : std::nullopt;
        if (!count || *count == 0 || *count > kMostClasses || !first || *first > kMostClasses || owner != *image) return std::nullopt;
        Il2Cpp game;
        game.identity_ = module->identity;
        game.image_ = *image;
        game.class_table_ = *table;
        game.first_class_ = *first;
        game.class_count_ = *count;
        return game;
    }
    return std::nullopt;
}

bool Il2Cpp::is_reference(Kind kind) noexcept {
    return kind == Kind::Class || kind == Kind::Generic || kind == Kind::Object || kind == Kind::Vector || kind == Kind::Array;
}

std::optional<Il2Cpp::Kind> Il2Cpp::kind_of(const Process& process, std::uint64_t type) {
    const auto info = process.read<TypeInfo>(type);
    return info ? std::optional(static_cast<Kind>(info->kind)) : std::nullopt;
}

std::optional<Il2Cpp::Kind> Il2Cpp::kind_of_class(const Process& process, std::uint64_t type_class) {
    return type_class ? kind_of(process, type_class + offsetof(ClassHead, own_type)) : std::nullopt;
}

std::optional<std::uint64_t> Il2Cpp::class_named(const Process& process, std::string_view name) {
    if (const auto known = classes_.find(name); known != classes_.end()) return known->second;
    const auto now = std::chrono::steady_clock::now();
    if (const auto missed = missing_.find(name); missed != missing_.end() && now - missed->second < kSearchAgain) return std::nullopt;

    // The engine creates a class when the game first needs it; until then its place in the table is empty.
    std::vector<std::uint64_t> table(class_count_);
    std::optional<std::uint64_t> found;
    bool only = process.read(class_table_ + 8ull * first_class_, std::as_writable_bytes(std::span(table)));
    for (std::size_t i = 0; only && i < table.size(); ++i) {
        const auto head = table[i] ? process.read<ClassHead>(table[i]) : std::nullopt;
        if (!head || head->image != image_ || head->declaring != 0 || text_at(process, head->name) != name) continue;
        only = !found; // the same name in two namespaces cannot be told apart
        found = table[i];
    }
    if (!only || !found) {
        missing_.insert_or_assign(std::string(name), now);
        return std::nullopt;
    }
    missing_.erase(std::string(name));
    classes_.emplace(name, *found);
    return found;
}

// The most derived class wins, as in the language. `X` also finds the variable behind the property X.
std::optional<Il2Cpp::Field> Il2Cpp::field_of(const Process& process, std::uint64_t type_class, std::string_view name) {
    std::pair key(type_class, std::string(name));
    if (const auto known = fields_.find(key); known != fields_.end()) return known->second;
    const auto property = "<" + key.second + ">k__BackingField";
    auto current = type_class;
    for (int depth = 0; current != 0 && depth < kDeepestClass; ++depth) {
        const auto head = process.read<ClassHead>(current);
        const auto count = process.read<std::uint16_t>(current + kClassFieldCount);
        const auto list = process.read<std::uint64_t>(current + kClassFields);
        // Without a list, the class is not ready yet: nothing to remember.
        if (!head || !count || *count > kMostFields || !list || (*count > 0 && *list == 0)) return std::nullopt;
        std::vector<FieldInfo> fields(*count);
        if (!fields.empty() && !process.read(*list, std::as_writable_bytes(std::span(fields)))) return std::nullopt;
        for (const auto& field : fields) {
            const auto label = text_at(process, field.name);
            if (!label || (*label != name && *label != property)) continue;
            const auto type = process.read<TypeInfo>(field.type);
            if (!type) return std::nullopt;
            std::optional<Field> found;
            // A constant has no place in memory, and a negative position means one per thread.
            if (!(type->attributes & kFieldLiteral) && field.offset >= 0) {
                found = Field{current, field.offset, static_cast<Kind>(type->kind), (type->attributes & kFieldStatic) != 0};
                // The engine does not say how large a type of the game is here, but the next variable of the object does.
                found->is_whole = !found->is_static && found->kind == Kind::ValueType &&
                    std::ranges::any_of(fields, [&](const FieldInfo& next) {
                        const auto other = next.offset == field.offset + 4 ? process.read<TypeInfo>(next.type) : std::nullopt;
                        return other && !(other->attributes & (kFieldLiteral | kFieldStatic));
                    });
            }
            return fields_.emplace(std::move(key), found).first->second;
        }
        current = head->parent;
    }
    if (current == 0) fields_.emplace(std::move(key), std::nullopt);
    return std::nullopt;
}

std::optional<std::uint64_t> Il2Cpp::object_at(const Process& process, std::uint64_t reference) {
    const auto object = process.read<std::uint64_t>(reference);
    if (!object || *object == 0) return std::nullopt;
    const auto type_class = process.read<std::uint64_t>(*object);
    if (!type_class || *type_class == 0) return std::nullopt;
    // Unity keeps the managed half of a destroyed object, without its native half.
    if (const auto native = field_of(process, *type_class, "m_CachedPtr"); native && !native->is_static) {
        const auto alive = process.read<std::uint64_t>(*object + native->offset);
        if (!alive || *alive == 0) return std::nullopt;
    }
    return object;
}

// Path: Class.field.field, each with an optional [number]. A leading ~ is accepted for compatibility
// with the other readers: here a paused game keeps everything within reach.
Il2Cpp::Place Il2Cpp::locate(const Process& process, std::string_view path) {
    if (path.starts_with('~')) path.remove_prefix(1);
    const auto dot = path.find('.');
    if (dot == 0 || dot == std::string_view::npos) return {};
    const auto root = class_named(process, path.substr(0, dot));
    if (!root) return {};
    path.remove_prefix(dot + 1);

    std::uint64_t object = 0; // none yet: the first field belongs to the class itself
    for (;;) {
        const auto end = path.find('.');
        auto step = path.substr(0, end);
        std::optional<std::int32_t> key;
        if (const auto bracket = step.find('['); bracket != std::string_view::npos) {
            const auto digits = step.substr(bracket + 1);
            std::int32_t number = 0;
            const auto [rest, error] = std::from_chars(digits.data(), digits.data() + digits.size(), number);
            if (error != std::errc() || rest != digits.data() + digits.size() - 1 || *rest != ']') return {};
            key = number;
            step = step.substr(0, bracket);
        }
        if (step.empty()) return {};

        const auto type_class = object ? process.read<std::uint64_t>(object) : root;
        const auto field = type_class ? field_of(process, *type_class, step) : std::nullopt;
        if (!field || field->is_static != (object == 0)) return {};
        const auto start = object ? std::optional(object) : process.read<std::uint64_t>(field->owner + kClassStatics);
        if (!start || *start == 0) return {};
        Place place{Access::Ok, *start + static_cast<std::uint32_t>(field->offset), field->kind, field->is_whole};

        if (key) {
            if (!is_reference(place.kind)) return {Access::WrongType};
            const auto collection = object_at(process, place.address);
            if (!collection) return {};
            place = item(process, *collection, *key);
            if (place.status != Access::Ok) return place;
        }
        if (end == std::string_view::npos) return place;
        if (!is_reference(place.kind)) return {Access::WrongType};
        const auto next = object_at(process, place.address);
        if (!next) return {};
        object = *next;
        path.remove_prefix(end + 1);
    }
}

// [n] is the key in a dictionary and the position in a list.
Il2Cpp::Place Il2Cpp::item(const Process& process, std::uint64_t object, std::int32_t key) {
    const auto type_class = process.read<std::uint64_t>(object);
    const auto head = type_class ? process.read<ClassHead>(*type_class) : std::nullopt;
    const auto name = head ? text_at(process, head->name) : std::nullopt;
    if (!name) return {};
    if (*name == "List`1") return list_item(process, object, *type_class, key);
    if (*name == "Dictionary`2") return dictionary_item(process, object, *type_class, key);
    return {Access::WrongType};
}

Il2Cpp::Place Il2Cpp::list_item(const Process& process, std::uint64_t object, std::uint64_t object_class, std::int32_t index) {
    const auto items = field_of(process, object_class, "_items"), size = field_of(process, object_class, "_size");
    if (!items || !size || !is_reference(items->kind) || size->kind != Kind::Int32) return {};
    const auto count = process.read<std::int32_t>(object + size->offset);
    const auto array = process.read<std::uint64_t>(object + items->offset);
    if (!count || !array || *array == 0 || index < 0 || index >= *count) return {};
    const auto length = process.read<std::uint64_t>(*array + kArrayLength);
    const auto array_class = process.read<std::uint64_t>(*array);
    const auto head = array_class ? process.read<ClassHead>(*array_class) : std::nullopt;
    const auto kind = head ? kind_of_class(process, head->element) : std::nullopt;
    if (!length || !kind || static_cast<std::uint64_t>(index) >= *length) return {};
    std::uint64_t item_size;
    switch (*kind) {
        case Kind::Int32: case Kind::UInt32: case Kind::Single: item_size = 4; break;
        case Kind::Int64: case Kind::UInt64: case Kind::Double: item_size = 8; break;
        default: if (!is_reference(*kind)) return {Access::WrongType}; item_size = 8;
    }
    return {Access::Ok, *array + kArrayItems + item_size * static_cast<std::uint32_t>(index), *kind};
}

Il2Cpp::Place Il2Cpp::dictionary_item(const Process& process, std::uint64_t object, std::uint64_t object_class, std::int32_t key) {
    const auto entries = field_of(process, object_class, "_entries"), used = field_of(process, object_class, "_count");
    if (!entries || !used || !is_reference(entries->kind) || used->kind != Kind::Int32) return {};
    const auto count = process.read<std::int32_t>(object + used->offset);
    const auto array = process.read<std::uint64_t>(object + entries->offset);
    if (!count || *count <= 0 || static_cast<std::uint32_t>(*count) > kMostItems || !array || *array == 0) return {};
    const auto length = process.read<std::uint64_t>(*array + kArrayLength);
    const auto array_class = process.read<std::uint64_t>(*array);
    const auto head = array_class ? process.read<ClassHead>(*array_class) : std::nullopt;
    if (!length || !head || static_cast<std::uint64_t>(*count) > *length) return {};

    const auto hash = field_of(process, head->element, "hashCode"), name = field_of(process, head->element, "key"),
               value = field_of(process, head->element, "value");
    const auto whole = process.read<std::uint32_t>(head->element + kClassInstanceSize);
    if (!hash || !name || !value || !whole || *whole <= kObjectHeader || *whole > 0x100) return {};
    // Positions inside a value count the header that only a boxed one has.
    const auto size = *whole - kObjectHeader, hash_at = hash->offset - kObjectHeader, key_at = name->offset - kObjectHeader,
               value_at = value->offset - kObjectHeader;
    const auto four = [&](std::uint64_t at) { return at <= size && size - at >= 4; }; // a position before the item wraps to a huge one
    if ((name->kind != Kind::Int32 && name->kind != Kind::ValueType) || !four(hash_at) || !four(key_at) || !four(value_at) || value_at - key_at != 4)
        return {Access::WrongType};

    std::vector<std::byte> all(size * static_cast<std::uint32_t>(*count));
    if (!process.read(*array + kArrayItems, all)) return {Access::ReadFailed};
    for (std::uint64_t at = 0; at < all.size(); at += size) {
        std::int32_t found_hash, found_key;
        std::memcpy(&found_hash, all.data() + at + hash_at, 4);
        std::memcpy(&found_key, all.data() + at + key_at, 4);
        if (found_hash >= 0 && found_key == key) return {Access::Ok, *array + kArrayItems + at + value_at, value->kind};
    }
    return {};
}

Access Il2Cpp::read(const Process& process, std::string_view path, double& value) {
    const auto place = locate(process, path);
    if (place.status != Access::Ok) return place.status;
    const auto as = [&]<class T>(T) {
        const auto found = process.read<T>(place.address);
        if (!found) return Access::ReadFailed;
        value = static_cast<double>(*found);
        return Access::Ok;
    };
    switch (place.kind) {
        case Kind::Bool: return as(std::uint8_t{});
        case Kind::Int32: return as(std::int32_t{});
        case Kind::UInt32: return as(std::uint32_t{});
        case Kind::Single: return as(float{});
        case Kind::Double: return as(double{});
        case Kind::ValueType: return as(std::int32_t{}); // an enum, such as the state of the game
        default: return Access::WrongType;
    }
}

Access Il2Cpp::write(const Process& process, std::string_view path, double value) {
    const auto place = locate(process, path); // found again every time: the game may have replaced the object
    if (place.status != Access::Ok) return place.status;
    const auto as = [&]<class T>(T) {
        if constexpr (std::is_integral_v<T>) {
            if (value != std::trunc(value) || value < static_cast<double>(std::numeric_limits<T>::min()) ||
                value > static_cast<double>(std::numeric_limits<T>::max())) return Access::WriteFailed;
        } else {
            if (!std::isfinite(static_cast<T>(value))) return Access::WriteFailed;
        }
        return process.write(place.address, static_cast<T>(value)) ? Access::Ok : Access::WriteFailed;
    };
    switch (place.kind) {
        case Kind::Bool: return value == 0 || value == 1 ? as(std::uint8_t{}) : Access::WriteFailed;
        case Kind::Int32: return as(std::int32_t{});
        case Kind::UInt32: return as(std::uint32_t{});
        case Kind::Single: return as(float{});
        case Kind::Double: return as(double{});
        case Kind::ValueType: return place.is_whole ? as(std::int32_t{}) : Access::WrongType; // an enum
        default: return Access::WrongType;
    }
}

} // namespace trainer
