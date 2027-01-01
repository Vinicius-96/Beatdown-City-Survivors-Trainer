// The native core runs against a small fake Unity IL2CPP runtime laid out in this process's own
// memory: PE headers with exports, the machine code it decodes, classes, fields and objects.
#include <gtest/gtest.h>

#include <cstring>
#include <deque>
#include <initializer_list>
#include <limits>
#include <string>
#include <vector>

#include "il2cpp.h"
#include "trainer_native.h"

using trainer::Access;

namespace {

enum : std::uint8_t { kBool = 2, kInt = 8, kUInt = 9, kLong = 0xA, kFloat = 0xC, kDouble = 0xD, kString = 0xE, kEnum = 0x11, kClass = 0x12, kGeneric = 0x15, kVector = 0x1D };
constexpr std::uint16_t kStatic = 0x10, kLiteral = 0x40;

template <class T> std::uint64_t address(const T* pointer) { return reinterpret_cast<std::uint64_t>(pointer); }

struct Type { std::uint64_t data = 0; std::uint16_t attributes = 0; std::uint8_t kind = 0, flags = 0; std::uint32_t pad = 0; };
struct FieldInfo { const char* name; Type* type; std::uint64_t owner; std::int32_t offset; std::uint32_t token; };

struct Class {
    std::byte memory[0x140]{};
    template <class T> void put(std::size_t at, const T& value) { std::memcpy(memory + at, &value, sizeof value); }
};
struct Object {
    alignas(8) std::byte memory[0x200]{};
    explicit Object(const Class* type) { put(0, address(type)); }
    template <class T> void put(std::size_t at, const T& value) { std::memcpy(memory + at, &value, sizeof value); }
    template <class T> T get(std::size_t at) const { T value; std::memcpy(&value, memory + at, sizeof value); return value; }
};
struct FieldSpec { const char* name; std::uint8_t kind; std::int32_t offset; std::uint16_t attributes = 0; };

struct FakeGame {
    static constexpr std::uint32_t kSize = 0x4000, kExports = 0x400, kCode = 0x1000, kData = 0x3000, kFirstClass = 7;

    std::vector<std::uint64_t> storage = std::vector<std::uint64_t>(kSize / 8);
    std::deque<Type> types;
    std::deque<std::vector<FieldInfo>> fields;
    std::deque<Class> classes;
    std::deque<Object> objects;
    std::vector<std::uint64_t> table = std::vector<std::uint64_t>(64);
    struct Metadata { std::int32_t first = kFirstClass, exported = -1; std::uint64_t unused = 0; const void* image = nullptr; } metadata;
    struct Image { const char* name; std::uint64_t unused[2]{}; std::uint32_t count = 0, pad = 0; std::uint64_t unused2 = 0; Metadata* metadata = nullptr; } image{"Assembly-CSharp.dll"}, other{"mscorlib.dll"};
    struct Assembly { Image* image; } other_assembly{&other}, assembly{&image};
    std::uint64_t assemblies[2]{address(&other_assembly), address(&assembly)};
    std::uint32_t loaded = 0;
    trainer::Process process;

    Class *unity, *manager, *entity, *player, *timer, *bonus, *upgrades;
    Object *manager_statics, *player_statics, *upgrade_statics, *manager_object, *player_object, *timer_object, *list, *list_items, *dictionary, *entries, *first_bonus, *second_bonus;

    FakeGame() {
        image.metadata = &metadata;
        metadata.image = &image;
        headers();
        code();

        unity = add("Object", nullptr, {{"m_CachedPtr", kClass, 0x10}}, false);
        manager = add("GameManager", unity, {{"Instance", kClass, 0, kStatic}, {"gameState", kEnum, 8, kStatic}, {"Limit", kInt, 0, kStatic | kLiteral},
            {"perThread", kInt, -1, kStatic}, {"rerolls", kInt, 0x20}, {"score", kUInt, 0x24}, {"won", kBool, 0x28}, {"precise", kDouble, 0x30}, {"title", kString, 0x38}, {"big", kLong, 0x40}});
        entity = add("EntityController", unity, {{"_health", kFloat, 0x20}, {"timer", kClass, 0x28}, {"buffs", kGeneric, 0x30}});
        player = add("PlayerController", entity, {{"<Instance>k__BackingField", kClass, 8, kStatic}, {"<Level>k__BackingField", kInt, 0x40}});
        timer = add("DeltaTimer", nullptr, {{"remaining", kFloat, 0x14}});
        bonus = add("Bonus", nullptr, {{"stat", kEnum, 0x10}, {"amount", kFloat, 0x14}});
        upgrades = add("UpgradeManager", nullptr, {{"stats", kGeneric, 0x10, kStatic}});

        manager_statics = statics(manager);
        player_statics = statics(player);
        upgrade_statics = statics(upgrades);
        manager_object = object(manager);
        player_object = object(player);
        timer_object = object(timer);
        manager_statics->put(0, address(manager_object));
        manager_statics->put(8, 6);
        manager_object->put(0x20, 3);
        manager_object->put(0x24, 4000000000u);
        manager_object->put(0x28, true);
        manager_object->put(0x30, 1.1);
        player_statics->put(8, address(player_object));
        player_object->put(0x20, 154.0f);
        player_object->put(0x28, address(timer_object));
        player_object->put(0x40, 12);
        timer_object->put(0x14, -1.0f);

        // List of two bonuses, with room for four.
        auto* list_class = add("List`1", nullptr, {{"_items", kVector, 0x10}, {"_size", kInt, 0x18}}, false);
        list = object(list_class);
        list_items = array(bonus, kClass, 4);
        list->put(0x10, address(list_items));
        list->put(0x18, 2);
        first_bonus = object(bonus);
        second_bonus = object(bonus);
        first_bonus->put(0x10, 6);
        first_bonus->put(0x14, -0.25f);
        second_bonus->put(0x10, 109);
        list_items->put(0x20, address(first_bonus));
        list_items->put(0x28, address(second_bonus));
        player_object->put(0x30, address(list));

        // Dictionary with a removed entry in the middle that still has its old key.
        auto* entry = add("Entry", nullptr, {{"hashCode", kInt, 0x10}, {"next", kInt, 0x14}, {"key", kEnum, 0x18}, {"value", kFloat, 0x1C}}, false);
        entry->put(0xF8, 0x20u);
        auto* dictionary_class = add("Dictionary`2", nullptr, {{"_entries", kVector, 0x18}, {"_count", kInt, 0x20}}, false);
        dictionary = object(dictionary_class);
        entries = array(entry, kEnum, 8);
        dictionary->put(0x18, address(entries));
        dictionary->put(0x20, 3);
        put_entry(0, 2, 2, 0.5f);
        put_entry(1, -1, 6, 99.0f);
        put_entry(2, 6, 6, -0.3f);
        put_entry(3, 14, 14, 77.0f); // beyond the count
        upgrade_statics->put(0x10, address(dictionary));
        EXPECT_TRUE(process.open(GetCurrentProcessId()));
    }

    std::uint8_t* bytes() { return reinterpret_cast<std::uint8_t*>(storage.data()); }
    std::uint64_t base() { return address(storage.data()); }
    template <class T> void put(std::uint32_t offset, const T& value) { std::memcpy(bytes() + offset, &value, sizeof value); }
    void put_entry(int index, std::int32_t hash, std::int32_t key, float value) {
        entries->put(0x20 + index * 16, hash);
        entries->put(0x28 + index * 16, key);
        entries->put(0x2C + index * 16, value);
    }

    void headers() {
        IMAGE_DOS_HEADER dos{};
        dos.e_magic = IMAGE_DOS_SIGNATURE;
        dos.e_lfanew = 0x80;
        put(0, dos);
        IMAGE_NT_HEADERS64 nt{};
        nt.Signature = IMAGE_NT_SIGNATURE;
        nt.FileHeader = {.Machine = IMAGE_FILE_MACHINE_AMD64, .NumberOfSections = 0, .TimeDateStamp = 0x1234, .SizeOfOptionalHeader = sizeof(IMAGE_OPTIONAL_HEADER64)};
        nt.OptionalHeader.SizeOfImage = kSize;
        nt.OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_EXPORT] = {kExports, 0x200};
        put(0x80, nt);
        // Four sorted names, whose ordinals are not in the same order.
        IMAGE_EXPORT_DIRECTORY exports{};
        exports.NumberOfFunctions = exports.NumberOfNames = 4;
        exports.AddressOfFunctions = kExports + 0x40;
        exports.AddressOfNames = kExports + 0x60;
        exports.AddressOfNameOrdinals = kExports + 0x80;
        put(kExports, exports);
        const char* names[]{"il2cpp_alloc", "il2cpp_domain_get_assemblies", "il2cpp_image_get_class", "il2cpp_shutdown"};
        const std::uint32_t functions[]{kCode + 0x800, kCode + 0x100, kCode, kCode + 0x810};
        const std::uint16_t ordinals[]{0, 2, 1, 3};
        std::uint32_t text = kExports + 0xA0;
        for (int i = 0; i < 4; ++i) {
            put(kExports + 0x40 + i * 4, functions[i]);
            put(kExports + 0x60 + i * 4, text);
            put(kExports + 0x80 + i * 2, ordinals[i]);
            std::memcpy(bytes() + text, names[i], std::strlen(names[i]));
            text += static_cast<std::uint32_t>(std::strlen(names[i])) + 1;
        }
    }

    void emit(std::uint32_t at, std::initializer_list<int> code_bytes) { for (const int byte : code_bytes) bytes()[at++] = static_cast<std::uint8_t>(byte); }
    void point(std::uint32_t end, std::uint32_t to) { put(end - 4, to - end); }

    void code() {
        // il2cpp_domain_get_assemblies
        emit(kCode, {0x48, 0x8B, 0x05, 0, 0, 0, 0, 0x48, 0x2B, 0x05, 0, 0, 0, 0, 0x48, 0xC1, 0xF8, 0x03});
        point(kCode + 7, kData + 8);
        point(kCode + 14, kData);
        put(kData, address(assemblies));
        put(kData + 8, address(assemblies + 2));
        // il2cpp_image_get_class -> index of the class -> class of that index
        emit(kCode + 0x100, {0xE9, 0, 0, 0, 0});
        point(kCode + 0x105, kCode + 0x200);
        for (const std::uint32_t at : {0x217u, 0x250u}) { // it ends in two places
            emit(kCode + at, {0x48, 0x83, 0xC4, 0x28, 0xE9, 0, 0, 0, 0});
            point(kCode + at + 9, kCode + 0x300);
        }
        emit(kCode + 0x320, {0x48, 0x8B, 0x05, 0, 0, 0, 0, 0x48, 0x8D, 0x34, 0xF8});
        point(kCode + 0x327, kData + 0x10);
        put(kData + 0x10, address(table.data()));
    }

    Class* add(const char* name, const Class* parent, std::initializer_list<FieldSpec> specs, bool from_game = true) {
        auto& type = classes.emplace_back();
        auto& list_of_fields = fields.emplace_back();
        for (const auto& spec : specs)
            list_of_fields.push_back({spec.name, &types.emplace_back(Type{0, spec.attributes, spec.kind}), address(&type), spec.offset, 0});
        type.put(0x00, from_game ? address(&image) : address(&other));
        type.put(0x10, name);
        type.put(0x20, Type{0, 0, static_cast<std::uint8_t>(std::strcmp(name, "Entry") == 0 ? kEnum : kClass)});
        type.put(0x58, address(parent));
        type.put(0x80, address(list_of_fields.data()));
        type.put(0x124, static_cast<std::uint16_t>(list_of_fields.size()));
        if (from_game) {
            table[kFirstClass + loaded++] = address(&type);
            image.count = loaded + 3; // some classes have not been needed by the game yet
        }
        return &type;
    }
    Object* object(const Class* type) {
        auto& item = objects.emplace_back(type);
        item.put(0x10, std::uint64_t{1}); // native half of a Unity object
        return &item;
    }
    Object* statics(Class* type) {
        auto& item = objects.emplace_back(nullptr);
        type->put(0xB8, address(&item));
        return &item;
    }
    Object* array(const Class* element, std::uint8_t kind, std::uint64_t length) {
        auto* type = add("Array", nullptr, {}, false);
        type->put(0x40, address(element));
        type->put(0x20, Type{0, 0, kVector});
        auto* item = object(type);
        const_cast<Class*>(element)->put(0x20, Type{0, 0, kind});
        item->put(0x18, length);
        return item;
    }
};

class Il2CppTest : public ::testing::Test {
protected:
    FakeGame fake;
    std::optional<trainer::Il2Cpp> game;

    bool attach() {
        game = trainer::Il2Cpp::attach(fake.process, fake.base());
        return game.has_value();
    }
    double read(const char* path) {
        double value = std::numeric_limits<double>::quiet_NaN();
        EXPECT_EQ(game->read(fake.process, path, value), Access::Ok) << path;
        return value;
    }
    Access status(const char* path) { double value; return game->read(fake.process, path, value); }
    Access write(const char* path, double value) { return game->write(fake.process, path, value); }
};

TEST_F(Il2CppTest, ReadsEveryKindOfPath) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(game->identity().timestamp, 0x1234u);
    EXPECT_EQ(game->identity().size, FakeGame::kSize);
    EXPECT_EQ(read("GameManager.gameState"), 6);
    EXPECT_EQ(read("GameManager.Instance.rerolls"), 3);
    EXPECT_EQ(read("GameManager.Instance.score"), 4000000000.0);
    EXPECT_EQ(read("GameManager.Instance.won"), 1);
    EXPECT_EQ(read("GameManager.Instance.precise"), 1.1);
    EXPECT_EQ(read("PlayerController.Instance.Level"), 12);
    EXPECT_EQ(read("PlayerController.Instance._health"), 154); // declared by a parent
    EXPECT_EQ(read("PlayerController.Instance.timer.remaining"), -1);
    EXPECT_EQ(read("~PlayerController.Instance.timer.remaining"), -1);
}

TEST_F(Il2CppTest, FindsItemsOfListsAndDictionaries) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(read("PlayerController.Instance.buffs[0].stat"), 6);
    EXPECT_EQ(read("PlayerController.Instance.buffs[0].amount"), -0.25);
    EXPECT_EQ(read("PlayerController.Instance.buffs[1].stat"), 109);
    EXPECT_EQ(status("PlayerController.Instance.buffs[2].stat"), Access::NotFound);
    EXPECT_EQ(status("PlayerController.Instance.buffs[-1].stat"), Access::NotFound);
    EXPECT_EQ(read("UpgradeManager.stats[2]"), 0.5);
    EXPECT_EQ(read("UpgradeManager.stats[6]"), static_cast<double>(-0.3f)); // not the removed one
    EXPECT_EQ(status("UpgradeManager.stats[14]"), Access::NotFound);        // beyond the count
    EXPECT_EQ(status("PlayerController.Instance.timer[0]"), Access::WrongType);
    EXPECT_EQ(status("GameManager.Instance.rerolls[0]"), Access::WrongType);
}

TEST_F(Il2CppTest, WritesOnlyTheRequestedValue) {
    ASSERT_TRUE(attach());
    const auto before = fake.player_object->memory;
    std::vector<std::byte> expected(before, before + sizeof fake.player_object->memory);
    EXPECT_EQ(write("PlayerController.Instance._health", 99.5), Access::Ok);
    const float written = 99.5f;
    std::memcpy(expected.data() + 0x20, &written, sizeof written);
    EXPECT_EQ(std::memcmp(expected.data(), fake.player_object->memory, expected.size()), 0);
    EXPECT_EQ(write("UpgradeManager.stats[6]", 1.5), Access::Ok);
    EXPECT_EQ(read("UpgradeManager.stats[6]"), 1.5);
    EXPECT_EQ(read("UpgradeManager.stats[2]"), 0.5);
    EXPECT_EQ(fake.entries->get<float>(0x2C + 16), 99.0f);
    EXPECT_EQ(write("GameManager.Instance.rerolls", 9), Access::Ok);
    EXPECT_EQ(read("GameManager.Instance.score"), 4000000000.0);
    EXPECT_EQ(write("GameManager.Instance.won", 0), Access::Ok);
    EXPECT_EQ(read("GameManager.Instance.won"), 0);
    EXPECT_EQ(write("GameManager.Instance.precise", 2.2), Access::Ok);
    EXPECT_EQ(read("GameManager.Instance.precise"), 2.2);
}

TEST_F(Il2CppTest, RefusesValuesThatDoNotFit) {
    ASSERT_TRUE(attach());
    for (const double value : {1.5, 3e9, -3e9}) EXPECT_EQ(write("GameManager.Instance.rerolls", value), Access::WriteFailed) << value;
    EXPECT_EQ(write("GameManager.Instance.score", -1), Access::WriteFailed);
    EXPECT_EQ(write("GameManager.Instance.won", 2), Access::WriteFailed);
    EXPECT_EQ(write("PlayerController.Instance._health", 1e300), Access::WriteFailed);
    EXPECT_EQ(read("GameManager.Instance.rerolls"), 3);
    EXPECT_EQ(read("PlayerController.Instance._health"), 154);
}

TEST_F(Il2CppTest, RefusesWhatItCannotUse) {
    ASSERT_TRUE(attach());
    for (const char* path : {"GameManager.Instance", "GameManager.Instance.title", "GameManager.Instance.big", "PlayerController.Instance._health.x"})
        EXPECT_EQ(status(path), Access::WrongType) << path;
    EXPECT_EQ(write("GameManager.gameState", 3), Access::WrongType); // the game's own type, of unknown size: only read
    EXPECT_EQ(read("GameManager.gameState"), 6);
    for (const char* path : {"", ".", "GameManager", "GameManager.", "GameManager..x", ".x", "~", "GameManager.Instance.", "Nobody.x", "Object.m_CachedPtr",
             "GameManager.rerolls", "GameManager.Instance.gameState", "GameManager.Instance.nothing", "GameManager.Limit", "GameManager.perThread",
             "UpgradeManager.stats[", "UpgradeManager.stats[]", "UpgradeManager.stats[x]", "UpgradeManager.stats[6", "UpgradeManager.stats[6]x", "UpgradeManager.[6]"})
        EXPECT_EQ(status(path), Access::NotFound) << path;
}

TEST_F(Il2CppTest, WritesAnEnumOnlyWhenItsSizeIsCertain) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(write("PlayerController.Instance.buffs[0].stat", 2), Access::Ok); // the amount starts right after it
    EXPECT_EQ(read("PlayerController.Instance.buffs[0].stat"), 2);
    EXPECT_EQ(read("PlayerController.Instance.buffs[0].amount"), -0.25);
    EXPECT_EQ(write("PlayerController.Instance.buffs[0].stat", 2.5), Access::WriteFailed);
}

TEST_F(Il2CppTest, FollowsReplacedObjects) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(read("PlayerController.Instance.Level"), 12);
    auto* next = fake.object(fake.player);
    next->put(0x40, 1);
    fake.player_statics->put(8, address(next));
    EXPECT_EQ(read("PlayerController.Instance.Level"), 1);
    fake.player_statics->put(8, std::uint64_t{0});
    EXPECT_EQ(status("PlayerController.Instance.Level"), Access::NotFound);
}

TEST_F(Il2CppTest, NeverTouchesADestroyedObject) {
    ASSERT_TRUE(attach());
    fake.player_object->put(0x10, std::uint64_t{0});
    EXPECT_EQ(status("PlayerController.Instance._health"), Access::NotFound);
    EXPECT_EQ(write("PlayerController.Instance._health", 1), Access::NotFound);
    EXPECT_EQ(fake.player_object->get<float>(0x20), 154.0f);
}

TEST_F(Il2CppTest, WaitsForAClassThatTheGameHasNotUsedYet) {
    const auto slot = std::find(fake.table.begin(), fake.table.end(), address(fake.player));
    *slot = 0;
    ASSERT_TRUE(attach());
    EXPECT_EQ(status("PlayerController.Instance.Level"), Access::NotFound);
    *slot = address(fake.player);
    fake.player->put(0x80, std::uint64_t{0}); // there, but still being prepared
    Sleep(1100);
    EXPECT_EQ(status("PlayerController.Instance.Level"), Access::NotFound);
    fake.player->put(0x80, address(fake.fields[3].data()));
    EXPECT_EQ(read("PlayerController.Instance.Level"), 12);
}

TEST_F(Il2CppTest, RefusesANameUsedByTwoClasses) {
    fake.add("DeltaTimer", nullptr, {});
    fake.add("GameManager", nullptr, {});
    ASSERT_TRUE(attach());
    EXPECT_EQ(status("GameManager.gameState"), Access::NotFound);
    EXPECT_EQ(read("PlayerController.Instance.timer.remaining"), -1); // reached through an object, so not ambiguous
}

TEST_F(Il2CppTest, IgnoresClassesInsideOthers) {
    auto* nested = fake.add("GameManager", nullptr, {});
    nested->put(0x50, address(fake.player));
    ASSERT_TRUE(attach());
    EXPECT_EQ(read("GameManager.gameState"), 6);
}

TEST_F(Il2CppTest, SurvivesDamagedStructures) {
    ASSERT_TRUE(attach());
    fake.dictionary->put(0x20, 1000); // more than the array holds
    EXPECT_EQ(status("UpgradeManager.stats[2]"), Access::NotFound);
    fake.dictionary->put(0x18, std::uint64_t{0x10});
    EXPECT_EQ(status("UpgradeManager.stats[2]"), Access::NotFound);
    fake.list->put(0x18, 1000);
    EXPECT_EQ(status("PlayerController.Instance.buffs[900].stat"), Access::NotFound);
    fake.player_statics->put(8, std::uint64_t{0x10});
    EXPECT_EQ(status("PlayerController.Instance.Level"), Access::NotFound);
    fake.entity->put(0x58, address(fake.entity)); // endless line of parents
    fake.player_statics->put(8, address(fake.player_object));
    EXPECT_EQ(status("PlayerController.Instance.never"), Access::NotFound);
}

TEST_F(Il2CppTest, RefusesADictionaryWhosePartsStartBeforeItsItems) {
    for (auto& fields : fake.fields) for (auto& field : fields)
        if (std::string_view(field.name) == "hashCode") field.offset = 0x0C;
    ASSERT_TRUE(attach());
    EXPECT_EQ(status("UpgradeManager.stats[6]"), Access::WrongType);
}
TEST_F(Il2CppTest, WaitsForTheEngine) {
    fake.put(FakeGame::kData + 8, address(fake.assemblies)); // no assembly yet
    EXPECT_FALSE(attach());
    fake.put(FakeGame::kData + 8, address(fake.assemblies + 2));
    fake.put(FakeGame::kData + 0x10, std::uint64_t{0}); // no classes yet
    EXPECT_FALSE(attach());
    fake.put(FakeGame::kData + 0x10, address(fake.table.data()));
    EXPECT_TRUE(attach());
}

TEST_F(Il2CppTest, RefusesAnUnknownEngine) {
    const auto refused_after = [&](std::uint32_t at) {
        const auto original = fake.bytes()[at];
        fake.bytes()[at] ^= 0xFF;
        const bool refused = !attach();
        fake.bytes()[at] = original;
        return refused;
    };
    EXPECT_TRUE(refused_after(0));                          // not a program
    EXPECT_TRUE(refused_after(FakeGame::kCode + 14));       // other code
    EXPECT_TRUE(refused_after(FakeGame::kCode + 0x100));
    EXPECT_TRUE(refused_after(FakeGame::kCode + 0x217 + 6)); // two different answers
    EXPECT_TRUE(refused_after(FakeGame::kCode + 0x320));
    EXPECT_TRUE(refused_after(FakeGame::kExports + 0xA0 + 13)); // il2cpp_domain_get_assemblies is gone
    fake.metadata.image = &fake.other;
    EXPECT_FALSE(attach());
    fake.metadata.image = &fake.image;
    fake.image.name = "Other.dll";
    EXPECT_FALSE(attach());
    EXPECT_FALSE(trainer::Il2Cpp::attach(fake.process, 0));
    fake.image.name = "Assembly-CSharp.dll";
    EXPECT_TRUE(attach());
}

// These go through the real DLL.
TEST(Abi, ReportsItsVersion) { EXPECT_EQ(trainer_abi_version(), 1); }

TEST(Abi, RefusesOtherProgramsAndMissingProcesses) {
    TrainerSession* session = nullptr;
    EXPECT_EQ(trainer_open(GetCurrentProcessId(), &session), TRAINER_NOT_SUPPORTED);
    EXPECT_EQ(session, nullptr);
    EXPECT_NE(trainer_open(0xFFFFFFF0, &session), TRAINER_OK);
    EXPECT_EQ(session, nullptr);
}

TEST(Abi, ChecksArguments) {
    double value = 0;
    std::uint32_t number = 0;
    EXPECT_EQ(trainer_open(1, nullptr), TRAINER_INVALID_ARGUMENT);
    EXPECT_EQ(trainer_read(nullptr, "Class.x", &value), TRAINER_INVALID_ARGUMENT);
    EXPECT_EQ(trainer_write(nullptr, "Class.x", 1), TRAINER_INVALID_ARGUMENT);
    EXPECT_EQ(trainer_image_identity(nullptr, &number, &number), TRAINER_INVALID_ARGUMENT);
    EXPECT_EQ(trainer_is_alive(nullptr), 0);
    trainer_close(nullptr);
}

} // namespace
