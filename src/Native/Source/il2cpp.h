// Named-variable access for Unity IL2CPP games. The engine keeps the name of every class and field
// in memory, so everything is found by name at run time and no address is hard-coded.
#pragma once
#include <cstddef>
#include <cstdint>
#include <chrono>
#include <map>
#include <optional>
#include <string>
#include <string_view>
#include <unordered_map>
#include <utility>

#include "process.h"

namespace trainer {

enum class Access { Ok, NotFound, WrongType, ReadFailed, WriteFailed };

struct ImageIdentity { std::uint32_t timestamp = 0, size = 0; };

class Il2Cpp {
public:
    static constexpr const wchar_t* kModule = L"GameAssembly.dll";
    static constexpr std::string_view kGameCode = "Assembly-CSharp.dll"; // where Unity puts the code of the game

    // `module` is where GameAssembly.dll is loaded. nullopt while the engine is starting or if it is an unknown one.
    static std::optional<Il2Cpp> attach(const Process& process, std::uint64_t module);

    ImageIdentity identity() const noexcept { return identity_; }

    Access read(const Process& process, std::string_view path, double& value);
    Access write(const Process& process, std::string_view path, double value);

private:
    enum class Kind : std::uint8_t {
        Bool = 0x02, Int32 = 0x08, UInt32 = 0x09, Int64 = 0x0A, UInt64 = 0x0B, Single = 0x0C, Double = 0x0D,
        String = 0x0E, ValueType = 0x11, Class = 0x12, Array = 0x14, Generic = 0x15, Object = 0x1C, Vector = 0x1D
    };
    struct Field { std::uint64_t owner = 0; std::int32_t offset = 0; Kind kind{}; bool is_static = false, is_whole = false; };
    // is_whole: a value of the game's own type that is known to take four bytes, such as an enum.
    struct Place { Access status = Access::NotFound; std::uint64_t address = 0; Kind kind{}; bool is_whole = false; };

    Il2Cpp() = default;
    static bool is_reference(Kind kind) noexcept;
    static std::optional<Kind> kind_of(const Process& process, std::uint64_t type);
    static std::optional<Kind> kind_of_class(const Process& process, std::uint64_t type_class);

    Place locate(const Process& process, std::string_view path);
    Place item(const Process& process, std::uint64_t object, std::int32_t key);
    Place list_item(const Process& process, std::uint64_t object, std::uint64_t object_class, std::int32_t index);
    Place dictionary_item(const Process& process, std::uint64_t object, std::uint64_t object_class, std::int32_t key);
    std::optional<std::uint64_t> class_named(const Process& process, std::string_view name);
    std::optional<Field> field_of(const Process& process, std::uint64_t type_class, std::string_view name);
    // Object that a reference points to; nullopt if it is null or if Unity has destroyed it.
    std::optional<std::uint64_t> object_at(const Process& process, std::uint64_t reference);

    ImageIdentity identity_;
    std::uint64_t image_ = 0, class_table_ = 0;
    std::uint32_t first_class_ = 0, class_count_ = 0;
    std::map<std::string, std::uint64_t, std::less<>> classes_;
    std::map<std::pair<std::uint64_t, std::string>, std::optional<Field>> fields_;
    std::map<std::string, std::chrono::steady_clock::time_point, std::less<>> missing_;
};

} // namespace trainer
